#!/usr/bin/env python3
# parents: @.frostline/graph/s-testing.xml
"""Run live tests from development and release builds. Keep the existing 0/1/2 exit contract."""

import subprocess
import sys
from pathlib import Path


def main() -> int:
    result = subprocess.run(
        ["uv", "run", "--quiet", "--with", "pytest", "--with", "pyyaml", "--with", "pillow", "pytest", *sys.argv[1:]],
        cwd=Path(__file__).resolve().parents[1],
    )
    return result.returncode if result.returncode in (0, 1) else 2


if __name__ == "__main__":
    sys.exit(main())
