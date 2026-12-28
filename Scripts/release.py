#!/usr/bin/env python3
# parents: @.frostline/graph/m-release.xml
"""Build, verify and publish a Microtools release on GitHub Releases.

    python Scripts/release.py <version> [--dry-run] [--repo OWNER/NAME]
                              [--resume] [--skip-tests] [-v]

<version> is Semantic Versioning with an optional leading v (v1.0.0, 0.2.0-beta.1).
Build metadata (+...) is not accepted: MSBuild rejects it and the tag carries it badly.

Dry run performs the complete local build and verification into artifacts/v<tag>/
and touches neither Git nor GitHub. Publishing additionally requires a clean tree,
a pushed HEAD, GitHub CLI authentication and write access to the repository.
The mod version is injected as <modVersion> into the packaged About.xml copy;
the source tree stays untouched.

Exit codes: 0 success, 1 failure, 2 invalid arguments.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PRODUCT = ROOT / "Source" / "Microtools" / "Microtools.csproj"
MOD = ROOT / "Mods" / "Microtools"
ASSETS = ROOT / "artifacts"
BUILD = ASSETS / ".build"
CHANGELOG = ROOT / "CHANGELOG.md"

MOD_NAME = "Microtools"
PACKAGE_ID = "alx.microtools"
STAGE_EXCLUDE = {"obj", "bin", ".git", ".gitignore", "*.pdb"}

SEMVER = re.compile(
    r"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)"
    r"(?:-(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*)?$"
)

VERBOSE = False


class ReleaseError(Exception):
    pass


# -------------------------------------------------------------------------------- output

def log(text: str = "") -> None:
    print(text, flush=True)


def fail(message: str, hint: str | None = None) -> None:
    print(f"error: {message}", file=sys.stderr)
    if hint:
        print(hint, file=sys.stderr)


class step:
    """One workflow stage: prints `label OK` on success. On failure prints FAIL, keeps
    every line the underlying command said (nothing is suppressed) and re-raises."""

    def __init__(self, label: str):
        self.label = label

    def __enter__(self):
        print(f"{self.label:<26} ", end="", flush=True)
        self.start = time.monotonic()
        return self

    def __exit__(self, exc_type, exc, tb):
        if exc is None:
            print(f"OK    {time.monotonic() - self.start:5.1f}s", flush=True)
        else:
            print("FAIL", file=sys.stderr, flush=True)
        return False


def skipped(label: str, reason: str) -> None:
    log(f"{label:<26} SKIP  {reason}")


# -------------------------------------------------------------------------------- subprocess

def run(*cmd, cwd: Path = ROOT, check: bool = True) -> subprocess.CompletedProcess:
    """Output is captured and shown only on failure or with -v: success stays one
    line per step while a broken build keeps its full compiler diagnostics."""
    cmd = [str(c) for c in cmd]
    if VERBOSE:
        log("$ " + " ".join(cmd))
    result = subprocess.run(cmd, cwd=cwd, text=True, capture_output=True)
    if result.returncode != 0 and check:
        if result.stdout.strip():
            print(result.stdout.rstrip(), file=sys.stderr)
        if result.stderr.strip():
            print(result.stderr.rstrip(), file=sys.stderr)
        raise ReleaseError(f"exit {result.returncode}: {' '.join(cmd[:5])}")
    return result


def gh(*args, repo: str | None = None, check: bool = True) -> subprocess.CompletedProcess:
    cmd = ["gh", *args] + (["--repo", repo] if repo else [])
    return run(*cmd, check=check)


def gh_json(*args, repo: str | None = None) -> dict:
    return json.loads(gh(*args, repo=repo).stdout)


# -------------------------------------------------------------------------------- git / github

def detect_repo() -> str:
    env = os.environ.get("MICROTOOLS_RELEASE_REPO")
    if env:
        return env
    url = run("git", "remote", "get-url", "origin").stdout.strip()
    match = re.search(r"github\.com[:/]([^/]+/[^/]+?)(?:\.git)?/?$", url)
    if not match:
        raise ReleaseError(f"cannot derive OWNER/NAME from the origin remote ({url!r}); pass --repo")
    return match.group(1)


def git_state(tag: str) -> dict:
    head = run("git", "rev-parse", "HEAD").stdout.strip()
    dirty = subprocess.run(["git", "status", "--porcelain", "--untracked-files=normal"], cwd=ROOT, text=True, capture_output=True).stdout
    refs = dict(line.split("\t")[::-1] for line in run("git", "ls-remote", "--tags", "origin", f"refs/tags/{tag}*").stdout.splitlines())
    # An annotated tag publishes its own object; the peeled ^{} entry is the commit.
    remote_tag = refs.get(f"refs/tags/{tag}^{{}}") or refs.get(f"refs/tags/{tag}")
    return {"head": head, "clean": dirty.strip() == "", "dirty_list": dirty, "remote_tag": remote_tag}


def release_notes(version: str) -> tuple[Path, bool]:
    """Notes from the CHANGELOG.md section of this version; second item is True when
    the section is missing and GitHub has to generate the notes instead."""
    path = BUILD / "release-notes.md"
    if CHANGELOG.exists():
        text = CHANGELOG.read_text(encoding="utf-8")
        match = re.search(rf"^## \[{re.escape(version)}\][^\n]*\n(.*?)(?=^## \[|\Z)", text, re.S | re.M)
        if match and match.group(1).strip():
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(match.group(1).strip() + "\n", encoding="utf-8")
            return path, False
    return path, True


def rollback_hint(tag: str, repo: str) -> str:
    return (
        "Nothing was overwritten. To roll back:\n"
        f"  gh release delete {tag} --repo {repo} --yes --cleanup-tag\n"
        f"  git tag -d {tag}\n"
        f"To continue the interrupted upload instead: python Scripts/release.py {tag[1:]} --resume"
    )


# -------------------------------------------------------------------------------- packaging

def excluded(path: Path) -> bool:
    return any(part in STAGE_EXCLUDE for part in path.parts) or path.suffix == ".pdb"


def stage_mod(version: str) -> Path:
    """A clean copy of the shipped mod with <modVersion> injected; the source
    tree stays untouched."""
    stage = BUILD / "stage" / MOD_NAME
    shutil.rmtree(stage, ignore_errors=True)
    shutil.copytree(MOD, stage, ignore=shutil.ignore_patterns(
        *[p for p in STAGE_EXCLUDE if "/" not in p]), dirs_exist_ok=True)
    for path in list(stage.rglob("*")):
        if excluded(path.relative_to(stage)):
            shutil.rmtree(path) if path.is_dir() else path.unlink()

    about = stage / "About" / "About.xml"
    text = about.read_text(encoding="utf-8")
    line = f"  <modVersion>{version}</modVersion>"
    if "<modVersion>" in text:
        text = re.sub(r"[ \t]*<modVersion>[^<]*</modVersion>", line, text)
    else:
        text = re.sub(r"([ \t]*<name>[^<]*</name>\n)", rf"\1{line}\n", text)
    about.write_text(text, encoding="utf-8")
    return stage


def verify_stage(stage: Path, version: str) -> None:
    dll = stage / "1.7" / "Assemblies" / "Microtools.dll"
    if not dll.is_file():
        raise ReleaseError("staged mod has no 1.7/Assemblies/Microtools.dll; did the Release build run?")
    if list(stage.rglob("*.pdb")):
        raise ReleaseError("staged mod contains .pdb files; Release build must not ship symbols")
    if f"<modVersion>{version}</modVersion>" not in (stage / "About" / "About.xml").read_text(encoding="utf-8"):
        raise ReleaseError(f"About.xml does not carry modVersion {version}")
    if version.encode() not in dll.read_bytes():
        raise ReleaseError(f"Microtools.dll does not embed version {version}; the build ignored -p:Version")
    for bundle in ("alx_microtools_shaders_linux", "alx_microtools_shaders_win", "alx_microtools_shaders_mac"):
        if not (stage / "AssetBundles" / bundle).is_file():
            raise ReleaseError(f"staged mod is missing AssetBundles/{bundle}; run without --skip-assets")


def package(stage: Path, out: Path, version: str) -> Path:
    zip_path = out / f"{MOD_NAME}-{version}.zip"
    zip_path.unlink(missing_ok=True)
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
        for path in sorted(stage.rglob("*")):
            if path.is_file():
                zf.write(path, path.relative_to(stage.parent))
    return zip_path


# -------------------------------------------------------------------------------- workflow

def preflight(args, tag: str, repo: str) -> dict:
    with step("Checking git and GitHub"):
        state = git_state(tag)
        if state["remote_tag"] and state["remote_tag"] != state["head"]:
            raise ReleaseError(f"remote tag {tag} points at {state['remote_tag'][:12]}, HEAD is {state['head'][:12]}; tags are never moved")
        if not args.resume:
            if not state["clean"]:
                print(state["dirty_list"], file=sys.stderr, end="")
                raise ReleaseError("uncommitted or untracked changes; commit or remove them first")
            if state["remote_tag"]:
                raise ReleaseError(f"tag {tag} already exists on origin; use --resume to continue a draft release")
        if gh("auth", "status", check=False).returncode != 0:
            raise ReleaseError("GitHub CLI is not authenticated", "run: gh auth login")
        # gh repo view takes the repository as a positional argument, not --repo.
        info = gh_json("repo", "view", repo, "--json", "viewerPermission,defaultBranchRef") if repo \
            else gh_json("repo", "view", "--json", "viewerPermission,defaultBranchRef")
        if info.get("viewerPermission") not in ("ADMIN", "MAINTAIN", "WRITE"):
            raise ReleaseError(f"{repo}: your permission is {info.get('viewerPermission')}; write access is required")
        run("git", "fetch", "--quiet", "origin")
        branch = f"origin/{info['defaultBranchRef']['name']}"
        if run("git", "merge-base", "--is-ancestor", state["head"], branch, check=False).returncode != 0:
            raise ReleaseError(f"HEAD {state['head'][:12]} is not on {branch}; push first")
        if gh("release", "view", tag, repo=repo, check=False).returncode == 0:
            if not gh_json("release", "view", tag, "--json", "isDraft", repo=repo)["isDraft"]:
                raise ReleaseError(f"release {tag} is already published; releases are never overwritten")
            if not args.resume:
                raise ReleaseError(f"draft release {tag} exists; rerun with --resume or delete it")
        return state


def build(version: str) -> Path:
    out = ASSETS / f"v{version}"
    shutil.rmtree(BUILD, ignore_errors=True)
    out.mkdir(parents=True, exist_ok=True)

    if not (MOD / "AssetBundles").is_dir():
        raise ReleaseError(f"{MOD.relative_to(ROOT)}/AssetBundles is missing; the mod needs its shader bundles")

    with step("Building Microtools (Release)"):
        run("dotnet", "build", PRODUCT, "-c", "Release", f"-p:Version={version}", "-m:1")

    with step("Staging mod"):
        stage = stage_mod(version)

    with step("Verifying package"):
        verify_stage(stage, version)

    with step("Packaging zip"):
        zip_path = package(stage, out, version)
        size = zip_path.stat().st_size
        if size < 10 * 1024:
            raise ReleaseError(f"{zip_path.name}: {size} bytes, expected a full mod package")

    with step("Generating checksums"):
        digest = hashlib.sha256(zip_path.read_bytes()).hexdigest()
        (out / "checksums.txt").write_text(f"{digest}  {zip_path.name}\n", encoding="utf-8")

    shutil.rmtree(BUILD, ignore_errors=True)
    return zip_path


def run_tests() -> None:
    """The gate: the RimWorld pytest suite against the live game via rwh."""
    with step("RimWorld pytest suite"):
        result = run(sys.executable, "Scripts/test.py", "--no-window", check=False)
        print(result.stdout.rstrip())
        if result.stderr.strip():
            print(result.stderr.rstrip(), file=sys.stderr)
        if result.returncode != 0:
            raise ReleaseError(f"Scripts/test.py exited {result.returncode}; fix the suite before publishing")


def publish(args, version: str, tag: str, repo: str, state: dict, zip_path: Path) -> str:
    files = [zip_path, zip_path.parent / "checksums.txt"]
    with step("Creating tag"):
        local = run("git", "rev-parse", "-q", "--verify", f"refs/tags/{tag}", check=False)
        if local.returncode == 0:
            if run("git", "rev-parse", f"{tag}^{{commit}}").stdout.strip() != state["head"]:
                raise ReleaseError(f"local tag {tag} points at another commit; tags are never moved")
        else:
            run("git", "tag", "-a", tag, "-m", f"{MOD_NAME} {tag}", state["head"])
        if state["remote_tag"] is None:
            run("git", "push", "--quiet", "origin", f"refs/tags/{tag}")
    try:
        with step("Preparing notes"):
            notes, generated = release_notes(version)
        with step("Creating release"):
            if gh("release", "view", tag, repo=repo, check=False).returncode != 0:
                options = ["--generate-notes"] if generated else ["--notes-file", notes]
                if "-" in version:
                    options.append("--prerelease")
                gh("release", "create", tag, "--draft", "--verify-tag", "--title", tag, *options, repo=repo)
            elif gh_json("release", "view", tag, "--json", "isPrerelease", repo=repo)["isPrerelease"] != ("-" in version):
                raise ReleaseError(f"the existing draft {tag} has another prerelease flag; delete it and rerun")
        with step("Uploading assets"):
            gh("release", "upload", tag, *[str(f) for f in files], "--clobber", repo=repo)
        with step("Verifying upload"):
            uploaded = {a["name"]: a["size"] for a in gh_json("release", "view", tag, "--json", "assets", repo=repo)["assets"]}
            for f in files:
                if uploaded.get(f.name) != f.stat().st_size:
                    raise ReleaseError(f"asset {f.name}: remote size {uploaded.get(f.name)} != local {f.stat().st_size}")
        with step("Publishing release"):
            gh("release", "edit", tag, "--draft=false", repo=repo)
    except ReleaseError:
        fail("the release was not completed", rollback_hint(tag, repo))
        raise
    if generated:
        log(f"{'':<26} notes were generated by GitHub; edit them at the release page if needed")
    return gh_json("release", "view", tag, "--json", "url", repo=repo)["url"]


def main(argv: list[str]) -> int:
    global VERBOSE
    parser = argparse.ArgumentParser(prog="release.py", description=__doc__.split("\n\n")[0], epilog=__doc__.split("\n\n", 1)[1],
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("version", help="release version, SemVer with an optional leading v")
    parser.add_argument("--dry-run", action="store_true", help="build and verify locally; no Git tags, no GitHub")
    parser.add_argument("--repo", metavar="OWNER/NAME", help="target repository (default: $MICROTOOLS_RELEASE_REPO, else the origin remote)")
    parser.add_argument("--resume", action="store_true", help="continue a draft release whose tag already points at HEAD")
    parser.add_argument("--skip-tests", action="store_true", help="publish without running the RimWorld pytest suite")
    parser.add_argument("-v", "--verbose", action="store_true", help="print every command")
    args = parser.parse_args(argv)
    VERBOSE = args.verbose

    version = args.version[1:] if args.version.startswith("v") else args.version
    if not SEMVER.match(version):
        fail(f"{args.version!r} is not a Semantic Version (examples: v1.0.0, 0.2.0-beta.1)", "build metadata (+...) is not accepted")
        return 2
    tag = f"v{version}"
    if shutil.which("dotnet") is None:
        fail("dotnet SDK not found on PATH")
        return 1
    try:
        repo = args.repo or detect_repo()
        log(f"{MOD_NAME} {tag}{' (prerelease)' if '-' in version else ''}{'  -- dry run' if args.dry_run else ''}")
        log(f"{repo}  {ROOT}\n")
        zip_path = build(version)
        if args.dry_run:
            log(f"\nDry run complete: {zip_path.relative_to(ROOT)} (nothing was tagged or published)")
            return 0
        state = preflight(args, tag, repo)
        if args.skip_tests:
            skipped("RimWorld pytest suite", "--skip-tests")
        else:
            run_tests()
        url = publish(args, version, tag, repo, state, zip_path)
        log(f"\nReleased {tag}\n{url}")
        log("remember: the Steam Workshop upload is manual; attach the same zip to item 3471834885")
        return 0
    except ReleaseError as e:
        fail(str(e))
        return 1
    except KeyboardInterrupt:
        fail("interrupted")
        return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
