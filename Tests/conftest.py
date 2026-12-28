# parents: @.frostline/graph/s-testing.xml
"""Collect live C# tests. Start RimWorld lazily, once per contiguous mod set."""
import json
import subprocess
from pathlib import Path

import pytest
import yaml

from reporting import Reporting

ROOT = Path(__file__).resolve().parents[1]
reporting = Reporting()


def pytest_configure(config):
    config.pluginmanager.register(reporting, "microtools-reporting")


def rwh(*args, mods=()):
    proc = subprocess.run(["rwh", "--json", *args], cwd=ROOT, text=True, capture_output=True)
    try:
        result = json.loads(proc.stdout)
    except ValueError:
        pytest.fail(f"Invalid rwh response: {proc.stdout}\n{proc.stderr}", pytrace=False)
    if args[0] == "run" and result.get("log") and result.get("error") != "STAND_BUSY":
        reporting.start(result["log"], mods)
    reporting.command(args, result, proc.stderr)
    if proc.returncode or "error" in result:
        pytest.fail(f"{result.get('error')}: {result.get('message', result)}\n{proc.stderr}", pytrace=False)
    return result


def pytest_addoption(parser):
    parser.addoption("--no-window", action="store_true", help="Render without a visible window")


def scenario_mods(path):
    relative = path.relative_to(ROOT / "Tests")
    if relative.parts[0] != "compatibility":
        return ()
    if len(relative.parts) < 3:
        raise pytest.Collector.CollectError(f"{path}: expected compatibility/<packageId>/test_*.csx")
    manifest = ROOT / "Tests" / "compatibility" / relative.parts[1] / "mods.yaml"
    try:
        data = yaml.safe_load(manifest.read_text(encoding="utf-8"))
    except (OSError, yaml.YAMLError) as error:
        raise pytest.Collector.CollectError(f"{manifest}: {error}") from error
    mods = data.get("with") if isinstance(data, dict) else None
    if (not isinstance(mods, list) or not mods or len(data) != 1
            or any(not isinstance(mod, str) or not mod.strip() or mod.startswith("-") for mod in mods)
            or len(set(mods)) != len(mods)):
        raise pytest.Collector.CollectError(f"{manifest}: expected 'with' listing unique package IDs")
    return tuple(mods)


class Game:
    run = None
    mods = None

    def ensure(self, mods, no_window):
        if self.run is not None and self.mods != mods:
            self.stop()
        if self.run is None:
            # rwh rejects concurrent starts. Never adopt an existing Run.
            extras = [arg for mod in mods for arg in ("--with", mod)]
            mode = ["--", "-NoWindow"] if no_window else []
            result = rwh("run", "--profile", "test", *extras, *mode, mods=mods)
            self.run = result["run"]
            self.mods = mods
            if not result["ready"]:
                pytest.fail(str(result))
        status = rwh("status")
        if status["run"] != self.run or status["state"] != "running":
            pytest.fail(f"Lost RimWorld run {self.run}: {status}")

        for warning in status.get("warnings", []):
            if "requires missing mod" in warning:
                pytest.fail(warning, pytrace=False)

    def stop(self):
        if self.run is not None:
            status = rwh("status")
            if status["run"] == self.run and status["state"] == "running":
                rwh("stop")
            self.run = None
            reporting.path = None


game = Game()


def pytest_sessionfinish(session):
    game.stop()


def pytest_collect_file(file_path, parent):
    if file_path.match("test_*.csx"):
        return Script.from_parent(parent, path=file_path)


class Script(pytest.File):
    def collect(self):
        item = Scenario.from_parent(self, name=self.path.stem)
        item.mods = scenario_mods(self.path)
        parts = self.path.relative_to(ROOT / "Tests").parts[:-1]
        if item.mods:
            item.add_marker("compatibility")
            parts = parts[2:]  # package IDs are not markers
        if "performance" in parts:
            item.add_marker("performance")
            dpa = "dubwise.dubsperformanceanalyzer.steam"
            if dpa not in item.mods:
                item.mods += (dpa,)
        for name in parts:
            if name in {"direct_haul", "direct_haul_storage_mode", "storage_lens",
                        "rendering", "pawns", "items", "buildings", "plants", "other"}:
                item.add_marker(name)
        yield item


class Scenario(pytest.Item):
    def reportinfo(self):
        return self.path, 0, self.name

    def setup(self):
        game.ensure(self.mods, self.config.getoption("--no-window"))

    def runtest(self):
        result = rwh("exec", "--file", str(self.path), "--timeout", "120")
        if self.get_closest_marker("performance"):
            from performance_report import save

            reporting.profiles.extend(save(result["stdout"], reporting.path.parent,
                                           self.path.relative_to(ROOT / "Tests")))
        if self.get_closest_marker("rendering"):
            from pixels import compare

            compare(result["stdout"], reporting.path.parent, self.path.relative_to(ROOT / "Tests"),
                    reporting.write, reporting.measurements)
