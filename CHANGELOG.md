# Changelog

## [Unreleased]

### Added
- Opt-in Storage Lens profiling with `Scripts/test.py -m performance` and per-run DPA results
- Live RimWorld tests using pytest and RWH for Direct Haul, Direct Haul Storage Mode, Storage Lens and Pick Up And Haul compatibility
- Windowed test runs with observation pauses by default. Use `Scripts/test.py --no-window` for unattended runs, including release checks.
- Compact test summaries with paths to `Player.log` and detailed diagnostics in each run’s `pytest/pytest.log`
- Structured logging seam `Microtools.Log`

## [0.4.0] - 2026-12-03

### Added
- RimWorld 1.7 support
