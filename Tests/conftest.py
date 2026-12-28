# parents: @.frostline/graph/s-testing.xml
"""Collect live C# tests. Start RimWorld lazily, once per contiguous mod set."""
import json
import subprocess
import time
from pathlib import Path

import pytest
import yaml

ROOT = Path(__file__).resolve().parents[1]


def rwh(*args):
    proc = subprocess.run(["rwh", "--json", *args], cwd=ROOT, text=True, capture_output=True)
    try:
        result = json.loads(proc.stdout)
    except ValueError:
        pytest.fail(f"Invalid rwh response: {proc.stdout}\n{proc.stderr}", pytrace=False)
    if proc.returncode or "error" in result:
        pytest.fail(f"{result.get('error')}: {result.get('message', result)}\n{proc.stderr}", pytrace=False)
    return result


def pytest_addoption(parser):
    parser.addoption("--window", action="store_true", help="Show RimWorld with observation pauses")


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

    def __init__(self):
        self.logs = []

    def ensure(self, mods, window):
        if self.run is not None and self.mods != mods:
            self.stop()
        if self.run is None:
            # rwh rejects concurrent starts. Never adopt an existing Run.
            extras = [arg for mod in mods for arg in ("--with", mod)]
            mode = [] if window else ["--", "-Headless"]
            result = rwh("run", "--profile", "test", *extras, *mode)
            self.run = result["run"]
            self.mods = mods
            self.logs.append((", ".join(mods) or "test", result["log"]))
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


game = Game()


def pytest_sessionfinish(session):
    game.stop()


def pytest_terminal_summary(terminalreporter):
    for profile, log in game.logs:
        terminalreporter.write_line(f"RimWorld [{profile}] {log}")


def pytest_collect_file(file_path, parent):
    if file_path.match("test_*.csx"):
        return Script.from_parent(parent, path=file_path)


class Script(pytest.File):
    def collect(self):
        item = Scenario.from_parent(self, name=self.path.stem)
        item.mods = scenario_mods(self.path)
        yield item


class Scenario(pytest.Item):
    def reportinfo(self):
        return self.path, 0, self.name

    def setup(self):
        game.ensure(self.mods, self.config.getoption("--window"))

    def runtest(self):
        rwh("exec", "--file", str(self.path), "--timeout", "120")

    def teardown(self):
        if self.config.getoption("--window"):
            time.sleep(1)
