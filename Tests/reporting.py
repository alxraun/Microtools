# parents: @.frostline/graph/s-testing.xml
"""Keep full RWH diagnostics with the Run and show only the game log path."""
import json
import shlex
from pathlib import Path

import pytest


class Reporting:
    def __init__(self):
        self.logs = []
        self.path = None
        self.failures = []

    @pytest.hookimpl(tryfirst=True)
    def pytest_configure(self, config):
        self.config = config
        self.compact = config.option.verbose < 2 and not config.option.collectonly
        if self.compact:
            config.option.no_header = True
        if self.compact and config.option.verbose == 0:
            config.option.verbose = -1

    def pytest_collection_finish(self, session):
        # Keep pytest's native diagnostics for collection errors.
        if self.compact and not session.testsfailed and session.items:
            session.config.option.no_summary = True

    def write(self, text):
        if self.path:
            with self.path.open("a", encoding="utf-8") as stream:
                print(text, file=stream)

    def start(self, player, mods):
        self.logs.append((", ".join(mods) or "test", player))
        run_dir = self.config.rootpath / Path(player).parent.parent
        self.path = run_dir / "pytest" / "pytest.log"
        self.path.parent.mkdir(exist_ok=True)
        self.write(f"pytest {pytest.__version__} {shlex.join(self.config.invocation_params.args)}")

    def command(self, args, result, stderr):
        self.write(f"$ rwh {shlex.join(args)}")
        details = dict(result)
        for key in ("stdout", "stderr", "message"):
            value = details.pop(key, None)
            if value:
                self.write(f"{key}: {value}")
        self.write(json.dumps(details, ensure_ascii=False, indent=2))
        if stderr:
            self.write(f"rwh stderr: {stderr}")

    @pytest.hookimpl(wrapper=True)
    def pytest_runtest_makereport(self, item, call):
        report = yield
        self.write(f"{item.nodeid} {report.when} {report.outcome} {report.duration:.3f}s")
        if report.failed:
            self.write(report.longreprtext)
            if self.compact:
                message = str(call.excinfo.value) if call.excinfo else report.longreprtext
                self.failures.append(failure(item, report, message))
        return report

    @pytest.hookimpl(wrapper=True, tryfirst=True)
    def pytest_sessionfinish(self, session):
        yield
        terminal = session.config.pluginmanager.getplugin("terminalreporter")
        if terminal and (self.logs or self.failures):
            terminal.write_line("")
            for message in self.failures:
                terminal.write_line(message, red=True)
            if self.failures and self.logs:
                terminal.write_line("")
            for label, player in self.logs:
                terminal.write_line(f"{label}  {player}" if len(self.logs) > 1 else player)


def failure(item, report, message):
    label = "FAIL" if report.when == "call" else "ERROR"
    path = item.path.relative_to(item.config.rootpath)
    lines = message.removeprefix("SCRIPT_ERROR: System.Exception: ").splitlines()
    first = lines[0] if lines else report.outcome
    if first.startswith(item.path.name + ":"):
        path = path.parent / first.split(" ", 1)[0]
        first = first.partition(" ")[2]
    details = [first, *(line for line in lines[1:] if line.startswith(("Expected:", "Actual:")))]
    return f"{label}  {path}" + "".join(f"\n      {line}" for line in details if line)
