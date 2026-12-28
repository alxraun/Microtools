# parents: @.frostline/graph/s-testing.xml
"""Compare independent RGB frame differences, ignoring the framebuffer alpha channel."""
from functools import lru_cache, reduce

import pytest
from PIL import Image, ImageChops

from render_report import Measurement, PixelMismatch, save


def changed(first, *others):
    channels = (channel for other in others
                for channel in ImageChops.difference(first, other).split())
    return reduce(ImageChops.lighter, channels).point(lambda value: 255 if value else 0)


def check(reference, observed, label, output, log):
    missing = ImageChops.subtract(reference, observed)
    extra = ImageChops.subtract(observed, reference)
    common = ImageChops.darker(reference, observed)
    lost, added = missing.histogram()[255], extra.histogram()[255]
    problems = []
    invalid = False
    for name, mask in (("reference", reference), ("overlay", observed)):
        bounds = mask.getbbox()
        if not bounds:
            invalid |= name == "reference"
            problems.append(f"empty {name}")
        elif 0 in bounds[:2] or bounds[2] == mask.width or bounds[3] == mask.height:
            invalid = True
            problems.append(f"clipped {name}")
    shared = common.histogram()[255]
    iou = None if invalid else shared / (shared + lost + added)
    result = "invalid" if invalid else "failed" if lost or added else "exact"
    if lost or added:
        problems.append(f"-{lost} +{added} px")
    log(f"{label} common={shared} missing={lost} excess={added}")
    if problems:
        output.mkdir(exist_ok=True, parents=True)
        Image.merge("RGB", (missing, extra, common)).save(output / f"{label}.png")
    return iou, shared, lost, added, result, ", ".join(problems)


def compare(stdout, directory, scenario, log, measurements):
    # Reuse decoded frames across all regions of a slot, bounded for large batches.
    @lru_cache(maxsize=12)
    def read(path):
        with Image.open(path) as image:
            return image.convert("RGB")

    output = directory / scenario.with_suffix("")
    parts = scenario.parts
    category = parts[parts.index("rendering") + 1] if scenario.parent.name != "rendering" else "other"
    rows = []
    for line in stdout.splitlines():
        if not line.startswith("PIXELS "):
            continue
        _, prefix, slot, slots, x, y, radius, item, _drawer, paved = line.split()
        x, y, radius = int(x), int(y), int(radius)
        box = x - radius, y - radius, x + radius, y + radius
        label = f"{prefix}-{item}-{slot}"

        batch, zoom = prefix.rsplit("-", 1)

        def record(kind, values):
            rows.append(Measurement(scenario.as_posix(), category, batch, item, int(slot),
                                    int(zoom), kind, *values))

        def frame(name):
            path = directory.parent / "screenshots" / f"{prefix}-{name}.png"
            image = read(path)
            if image.width != image.height or min(box) < 0 or max(box) > image.width:
                pytest.fail(f"{label} invalid capture {image.size} / {box}", pytrace=False)
            return image.crop(box)

        full = frame("full")
        baseline = directory.parent / "screenshots" / f"{prefix}-untapped.png"
        if baseline.exists() and changed(full, frame("untapped")).getbbox():
            output.mkdir(exist_ok=True, parents=True)
            changed(full, frame("untapped")).save(output / f"{label}-tap.png")
            for kind in ("Geometry", "Visibility"):
                record(kind, (None, None, None, None, "invalid", "frame changed on tap activation"))
            continue
        drift = changed(full, frame("restored"))
        if drift.getbbox():
            output.mkdir(exist_ok=True, parents=True)
            drift.save(output / f"{label}-unstable.png")
            for kind in ("Geometry", "Visibility"):
                record(kind, (None, None, None, None, "invalid", "unstable scene"))
            continue
        solo = full if slots == "1" else frame("solo" + slot)
        geometry = changed(frame("empty"), solo)
        if paved == "True":
            background = changed(frame("pavedEmpty"), frame("pavedFull"))
            geometry = ImageChops.lighter(geometry, background)
        candidate = changed(solo, frame("black" + slot), frame("white" + slot))
        record("Geometry", check(geometry, candidate, label + "-geometry", output, log))
        visible = geometry if slots == "1" else changed(full, frame("without" + slot))
        off = full if slots == "1" else frame("off" + slot)
        tinted = changed(off, frame("red" + slot), frame("green" + slot))
        record("Visibility", check(visible, tinted, label + "-visibility", output, log))
    read.cache_clear()
    if not rows:
        pytest.fail("No rendering measurements", pytrace=False)
    save(directory, rows)
    measurements.extend(rows)
    invalid, mismatches = [], []
    for row in rows:
        if row.result != "exact":
            message = f"{row.batch}-{row.zoom}-{row.thing}-{row.slot}-{row.check.lower()} {row.detail}"
            log(message)
            (invalid if row.result == "invalid" else mismatches).append(message)
    if invalid:
        pytest.fail(f"{len(invalid)} invalid measurements. {invalid[0]}", pytrace=False)
    if mismatches:
        raise PixelMismatch(f"{len(mismatches)} pixel checks failed. {mismatches[0]}", pytrace=False)
