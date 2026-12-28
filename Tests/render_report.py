# parents: @.frostline/graph/s-testing.xml
"""Rendering measurements shared by the terminal summary and per-Run CSV."""
import csv
from dataclasses import asdict, dataclass, fields
from statistics import mean

import pytest


class PixelMismatch(pytest.fail.Exception):
    """A measured difference, already counted in the compact report."""


@dataclass(frozen=True)
class Measurement:
    scenario: str
    category: str
    batch: str
    thing: str
    slot: int
    zoom: int
    check: str
    iou: float | None
    common: int | None
    missing: int | None
    excess: int | None
    result: str
    detail: str


def save(directory, rows):
    path = directory / "rendering" / "results.csv"
    path.parent.mkdir(exist_ok=True, parents=True)
    with path.open("a", newline="", encoding="utf-8") as stream:
        writer = csv.DictWriter(stream, fieldnames=[field.name for field in fields(Measurement)])
        if stream.tell() == 0:
            writer.writeheader()
        writer.writerows(asdict(row) for row in rows)


def percent(value):
    if value is None:
        return "—"
    if 0.9995 <= value < 1:
        return ">99.9%"
    return f"{value:.1%}"


def rates(rows):
    valid = [row for row in rows if row.result != "invalid"]
    if not valid:
        return "—", "—"
    match = sum(row.result == "exact" for row in valid) / len(valid)
    return percent(match), percent(mean(row.iou for row in valid))


def summary(rows, scenarios, seconds, verbose):
    things = {(r.scenario, r.batch, r.thing, r.slot) for r in rows}
    cases = "scenario" if scenarios == 1 else "scenarios"
    objects = "thing" if len(things) == 1 else "things"
    yield f"Rendering · {scenarios} {cases} · {len(things)} {objects} · {seconds:.1f}s"
    if not rows:
        return
    yield ""
    checks = ("Geometry", "Visibility")
    if verbose:
        yield f"{'':16}{'Geometry':>12}{'Visibility':>14}{'Mean IoU':>12}"
        for category in sorted({r.category for r in rows}) + [None]:
            subset = [r for r in rows if category is None or r.category == category]
            matches = [rates([r for r in subset if r.check == check])[0] for check in checks]
            yield f"{(category or 'Total').capitalize():16}{matches[0]:>12}{matches[1]:>14}{rates(subset)[1]:>12}"
        yield ""
    yield f"{'':16}{'Exact':>8}{'Failed':>9}{'Invalid':>10}{'Match':>9}{'Mean IoU':>12}"
    for check in checks:
        subset = [r for r in rows if r.check == check]
        counts = [sum(r.result == status for r in subset) for status in ("exact", "failed", "invalid")]
        match, iou = rates(subset)
        yield f"{check:16}{counts[0]:>8}{counts[1]:>9}{counts[2]:>10}{match:>9}{iou:>12}"
