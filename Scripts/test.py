# parents: @.frostline/graph/p-microtools.xml
"""Run the Pickle suite through rwh and report a verdict.

Usage:
    uv run Scripts/test.py [FEATURE ...] [--seed N] [--headed]

Features are .feature FILE NAMES (never paths), matched by Pickle's
-pickle-run filter. Default: microtools-smoke.feature

Exit contract:
    0  all scenarios passed
    1  at least one scenario failed, or the game exited nonzero
    2  the harness did not run (rwh failure, missing summary, empty match)
"""

from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path
from typing import NoReturn

PROJECT = Path(__file__).resolve().parent.parent
REPORT_DIR = ".rwh/runs/latest/pickle"  # repo-relative, passed to Pickle as-is
DEFAULT_FEATURES = ["microtools-smoke.feature"]


def console(msg: str) -> None:
    print(msg, file=sys.stderr)


def die(msg: str) -> NoReturn:
    console(f"error: {msg}")
    raise SystemExit(2)


def run(args: list[str]) -> int:
    console(f"+ {' '.join(args)}")
    return subprocess.run(args).returncode


def status() -> dict:
    proc = subprocess.run(
        ["rwh", "status", "--json"], capture_output=True, text=True
    )
    if proc.returncode != 0:
        die(f"rwh status failed: {proc.stderr.strip()}")
    try:
        return json.loads(proc.stdout)
    except json.JSONDecodeError as exc:
        die(f"rwh status returned invalid JSON: {exc}")


def locate_summary() -> Path | None:
    """The report dir path is interpreted by Pickle relative to the game
    process cwd inside the rwh sandbox; if it did not land in the repo,
    look for the sandbox fallback (PickleReports beside the saves) and
    copy it into the repo."""
    local = PROJECT / REPORT_DIR
    if (local / "summary.json").is_file():
        return local

    appdata = PROJECT / ".rwh/game/AppData"
    candidates = sorted(appdata.rglob("PickleReports/summary.json"))
    if not candidates:
        return None
    src = candidates[-1].parent
    console(f"note: reports landed outside the repo ({src}); copying to {REPORT_DIR}")
    shutil.copytree(
        src, local, dirs_exist_ok=True,
        ignore=shutil.ignore_patterns("*.rws"),
    )
    return local


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("features", nargs="*", default=DEFAULT_FEATURES,
                    help="feature file names")
    ap.add_argument("--seed", type=int, default=42)
    ap.add_argument("--headed", action="store_true",
                    help="show the game window (default: -NoWindow)")
    args = ap.parse_args()

    filter_ = ",".join(
        f if f.endswith(".feature") else f + ".feature" for f in args.features
    )

    game_args = [
        *(["-NoWindow"] if not args.headed else []),
        f"-pickle-run={filter_}",
        f"-pickle-seed={args.seed}",
        f"-pickle-report-dir={REPORT_DIR}",
        "-pickle-no-http",
    ]
    argv = ["rwh", "run",
            "--with", "rimworks.rimlogging",
            "--with", "rimworks.pickle",
            "--with", "alx.microtools.test",
            "--", *game_args]

    code = run(argv)
    if code != 0:
        # a stale active Run blocks the next one; stop it and retry once
        st0 = status()
        if st0.get("state") in ("running", "ready", "starting", "preparing"):
            console("stale active run detected; stopping it and retrying")
            run(["rwh", "stop"])
            code = run(argv)
    if code not in (0, 1):
        # rwh-level failure: preparation, launch, timeout
        console(f"harness did not run cleanly (rwh exit {code})")
        return 2

    st = status()
    game_exit = st.get("exitCode")
    if st.get("runError"):
        console(f"runError: {st['runError']}")
    if game_exit not in (0, None):
        console(f"game exited {game_exit}")

    summary_path = locate_summary()
    if summary_path is None:
        die(f"no summary.json found under {REPORT_DIR} or sandbox PickleReports; "
            "the harness did not run")

    summary = json.loads((summary_path / "summary.json").read_text())
    reason = summary.get("exitReason")
    console(
        f"pickle: {summary.get('passed')}/{summary.get('total')} passed, "
        f"{summary.get('failed')} failed, {summary.get('skipped')} skipped, "
        f"flaky={summary.get('flaky', 0)}, exitReason={reason} "
        f"({summary_path})"
    )
    for line in (summary_path / "summary.md").read_text().splitlines():
        console(f"  {line}")
    for s in summary.get("scenarios", []):
        if s.get("outcome") == "Failed":
            console(
                f"FAILED {s.get('feature')} :: {s.get('name')}: "
                f"{s.get('failureMessage', '')[:300]} "
                f"[{s.get('failingStep', '')}]"
            )

    if reason == "passed" and game_exit in (0, None):
        return 0
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
