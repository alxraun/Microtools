# parents: @.frostline/graph/s-testing.xml
"""Keep full RWH diagnostics with the Run and show only the game log path."""
import json
import shlex
from pathlib import Path

import pytest

from render_report import PixelMismatch, summary


class Reporting:
    def __init__(self):
        self.logs = []
        self.profiles = []
        self.path = None
        self.failures = []
        self.measurements = []
        self.render_cases = set()
        self.render_seconds = 0.0

    @pytest.hookimpl(tryfirst=True)
    def pytest_configure(self, config):
        self.config = config
        self.verbose = config.option.verbose
        self.compact = config.option.verbose < 2 and not config.option.collectonly
        if self.compact:
            config.option.no_header = True
        if self.compact and self.verbose >= 0:
            config.option.verbose = -1

    @pytest.hookimpl(tryfirst=True)
    def pytest_collection_finish(self, session):
        # Keep pytest's native diagnostics for collection errors.
        if self.compact and not session.testsfailed and session.items:
            session.config.option.no_summary = True
            # Suppress pytest's scenario counters only for a pure pixel run.
            if all(i.get_closest_marker("rendering") for i in session.items):
                session.config.option.verbose = -2
            elif self.verbose == 1:
                session.config.option.verbose = 1

    @pytest.hookimpl(wrapper=True)
    def pytest_runtest_protocol(self, item):
        # In a mixed -v run, keep individual gameplay results without rendering prefixes.
        option = item.config.option
        previous = option.verbose
        if previous == 1 and item.get_closest_marker("rendering"):
            option.verbose = -1
        try:
            return (yield)
        finally:
            option.verbose = previous

    @pytest.hookimpl(tryfirst=True)
    def pytest_report_teststatus(self, report):
        if self.compact and "rendering" in report.keywords and report.when == "call" and not report.skipped:
            return report.outcome, "", ""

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
        rendering = item.get_closest_marker("rendering") is not None
        if rendering:
            self.render_cases.add(item.nodeid)
            self.render_seconds += report.duration
        if report.failed:
            self.write(report.longreprtext)
            if self.compact and not (call.excinfo and isinstance(call.excinfo.value, PixelMismatch)):
                message = str(call.excinfo.value) if call.excinfo else report.longreprtext
                self.failures.append(failure(item, report, message, rendering))
        return report

    @pytest.hookimpl(wrapper=True, tryfirst=True)
    def pytest_sessionfinish(self, session):
        yield
        terminal = session.config.pluginmanager.getplugin("terminalreporter")
        if terminal and (self.logs or self.failures):
            for line in self.profiles:
                terminal.write_line(line)
            if self.compact and self.render_cases:
                for line in summary(self.measurements, len(self.render_cases), self.render_seconds, self.verbose == 1):
                    terminal.write_line(line)
            terminal.write_line("")
            for message in self.failures:
                terminal.write_line(message, red=True)
            if self.failures and self.logs:
                terminal.write_line("")
            for label, player in self.logs:
                terminal.write_line(f"{label}  {player}" if len(self.logs) > 1 else player)


def failure(item, report, message, rendering):
    label = "ERROR" if rendering or report.when != "call" else "FAIL"
    path = item.path.relative_to(item.config.rootpath)
    lines = message.removeprefix("SCRIPT_ERROR: System.Exception: ").splitlines()
    first = lines[0] if lines else report.outcome
    if first.startswith(item.path.name + ":"):
        path = path.parent / first.split(" ", 1)[0]
        first = first.partition(" ")[2]
    details = [first, *(line for line in lines[1:] if line.startswith(("Expected:", "Actual:")))]
    return f"{label}  {path}" + "".join(f"\n      {line}" for line in details if line)
