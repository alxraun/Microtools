# Changelog

## [Unreleased]

### Added
- Opt-in Storage Lens profiling with `Scripts/test.py -m performance` and per-run DPA results
- Live RimWorld tests using pytest and RWH for Direct Haul, Direct Haul Storage Mode, Storage Lens and Pick Up And Haul compatibility
- Windowed test runs by default. Use `Scripts/test.py --no-window` for unattended runs, including release checks.
- Compact test summaries with paths to `Player.log` and detailed diagnostics in each run’s `pytest/pytest.log`
- Structured logging seam `Microtools.Log`
- Opt-in pixel comparisons for map overlays with `Scripts/test.py -m rendering`

### Changed
- Storage Lens reuses static geometry, effect settings and prepared draw commands across frames. Opening and closing the lens no longer installs or removes Harmony patches.
- Storage Lens draws overlays from captured map geometry, including atlas UVs and multiple parts per thing.
- Direct Haul placement previews use the item graphic even when the source is off screen.
- Logging call sites are compiled out of release builds; debug builds keep the log seam and turn off engine stack traces in `Player.log`

## [0.4.0] - 2026-12-03

### Added
- RimWorld 1.7 support
