# parents: @.frostline/graph/s-testing.xml
"""Persist RWH DPA snapshots. Nested method times are inclusive and must not be summed."""
import csv
import json
import math
import subprocess
from pathlib import Path

import pytest


def git(*args):
    return subprocess.check_output(["git", *args], cwd=Path(__file__).parent.parent, text=True).strip()


def save(stdout, directory, scenario):
    rows = []
    phases = {}
    info = None
    for line in stdout.splitlines():
        if line.startswith("PERF\t"):
            info = line.split("\t")[1:]
        if not line.startswith("DPA\t"):
            continue
        _, phase, cycles, method, total, avg, maximum, calls, peak = line.split("\t")
        phases[phase] = int(cycles)
        rows.append(dict(scenario=scenario.as_posix(), phase=phase, frames=int(cycles),
                         method=method, total_ms=float(total), avg_ms=float(avg),
                         max_ms=float(maximum), calls=int(calls), max_calls=int(peak),
                         calls_per_frame=int(calls) / int(cycles)))
    if not info or phases.keys() != {"activation", "active", "deactivation"}:
        pytest.fail("Missing performance measurements", pytrace=False)
    things, frames, warmup, methods, off_frames, on_frames, off, on, build, mods, zoom, resolution = info
    if min(int(off_frames), int(on_frames)) < int(frames) or not all(
            math.isfinite(float(ms)) and float(ms) > 0 for ms in (off, on)):
        pytest.fail(f"Invalid performance measurements: {phases}, {off}, {on}", pytrace=False)
    with (directory.parent / "logs/Player.log").open(errors="replace") as stream:
        version = next(line.split(":", 1)[1].strip() for line in stream if line.startswith("Version:"))
    folder = directory / "performance"
    folder.mkdir(exist_ok=True)
    path = folder / "metadata.json"
    metadata = json.loads(path.read_text()) if path.exists() else {
        "commit": git("rev-parse", "HEAD"), "dirty": bool(git("status", "--porcelain")),
        "rimworld": version, "build": build, "mods": mods.split(","), "scenarios": {},
    }
    metadata["scenarios"][scenario.as_posix()] = dict(
        things=int(things), warmup_frames=int(warmup), frames=phases, methods_requested=int(methods),
        frame_time_ms=dict(baseline=float(off), active=float(on)), timing_frames=dict(baseline=int(off_frames), active=int(on_frames)),
        zoom=float(zoom), resolution=resolution)
    path.write_text(json.dumps(metadata, indent=2) + "\n")
    with (folder / "results.csv").open("a", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=rows[0])
        if not stream.tell():
            writer.writeheader()
        writer.writerows(rows)
    active = sorted((r for r in rows if r["phase"] == "active"), key=lambda r: -r["avg_ms"])
    lines = ["", f"Performance · {scenario.stem.removeprefix('test_')} · {things} things · {phases['active']} frames",
             f"Frame without DPA   baseline {float(off):.3f} ms   active {float(on):.3f} ms", "",
             f"{'Method (inclusive)':<46} {'Avg ms':>8} {'Max ms':>8} {'Calls/frame':>12}"]
    for row in active[:8]:
        name = ".".join(row["method"].split("(")[0].split(".")[-2:])
        lines.append(f"{name:<46} {row['avg_ms']:8.3f} {row['max_ms']:8.3f} {row['calls_per_frame']:12.2f}")
    for phase in ("activation", "deactivation"):
        peak = max((r for r in rows if r["phase"] == phase), key=lambda r: r["max_ms"])
        name = ".".join(peak["method"].split("(")[0].split(".")[-2:])
        lines.append(f"{phase.capitalize()} peak   {name}  {peak['max_ms']:.3f} ms")
    return lines
