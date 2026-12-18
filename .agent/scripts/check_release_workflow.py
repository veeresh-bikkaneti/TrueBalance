#!/usr/bin/env python3
"""Fail when the Windows release workflow drops its tag filter, its checksum step, its SHA256SUMS file,
its draft release step, its changelog check, its copy-the-exe-alone step, an action SHA pin, or a dotnet restore that is not locked.
Also fail when the release version stops coming from the tag, or when the About tab shows a number written into the source.

    python3 .agent/scripts/check_release_workflow.py
    python3 .agent/scripts/check_release_workflow.py --self-test
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = ROOT / ".github" / "workflows" / "release.yml"
CI_WORKFLOW = ROOT / ".github" / "workflows" / "ci.yml"
APP_VERSION = ROOT / "OfflineCPA" / "frontend" / "src" / "shared" / "version.ts"
TAG_ITEM = re.compile(r"""(?m)^[ \t]*-[ \t]+(?:"v\*"|'v\*')[ \t]*$""")
TAG_SHAPE = re.compile(r"\^v\[0-9\]\+")
SHA_PIN = re.compile(r"@[0-9a-f]{40}$")
OTHER_TRIGGERS = ("pull_request:", "workflow_dispatch:", "schedule:", "workflow_call:", "branches:")
DRAFT_PERMISSION = re.compile(r"(?m)^    permissions:[ \t]*\n      contents: write[ \t]*$")
ALONE_STEP = re.compile(
    r"(?ms)^[ \t]*-[ \t]+name:[ \t]*Self-test the exe alone[ \t]*$(.*?)(?=^[ \t]*-[ \t]+(?:name|uses):|\Z)"
)


def alone_missing(text: str) -> bool:
    """The exe must be self-tested from an empty folder that holds only the exe."""
    match = ALONE_STEP.search(text)
    return match is None or "RUNNER_TEMP" not in match.group(1) or "--self-test" not in match.group(1)


DOTNET_LINE = re.compile(r"(?m)^[^#\n]*\bdotnet[ \t]+(restore|build|test|publish)\b[^\n]*$")


def locked_missing(text: str) -> bool:
    """Every dotnet restore must be --locked-mode, and every build, test or publish must reuse it (--no-restore or --no-build)."""
    lines = [(m.group(1), m.group(0)) for m in DOTNET_LINE.finditer(text)]
    restores = [line for verb, line in lines if verb == "restore"]
    if not restores or any("--locked-mode" not in line for line in restores):
        return True
    return any("--no-restore" not in line and "--no-build" not in line for verb, line in lines if verb != "restore")


def action_refs(text: str) -> list[str]:
    refs: list[str] = []
    for line in text.splitlines():
        stripped = line.strip()
        if not stripped or stripped.startswith("#"):
            continue
        if stripped.startswith("-"):
            stripped = stripped[1:].strip()
        if not stripped.startswith("uses:"):
            continue
        ref = stripped[len("uses:") :].strip().strip("'\"")
        ref = ref.split("#", 1)[0].strip().strip("'\"")
        if ref:
            refs.append(ref)
    return refs


def problems(text: str) -> list[str]:
    found: list[str] = []
    if not TAG_ITEM.search(text) or not re.search(r"(?m)^on:\s*$", text):
        found.append("tag-filter")
    elif any(re.search(rf"(?m)^[ \t]*{re.escape(trigger)}\s*$", text) for trigger in OTHER_TRIGGERS):
        found.append("tag-filter")
    hashes = "Get-FileHash" in text or "sha256sum" in text
    if not hashes or len(re.findall(r"\.sha256\b", text)) < 2 or ".exe" not in text or ".zip" not in text:
        found.append("checksum")
    if "SHA256SUMS" not in text:
        found.append("sha256sums")
    if "gh release create" not in text or "--draft" not in text or not DRAFT_PERMISSION.search(text):
        found.append("draft")
    if "CHANGELOG.md" not in text:
        found.append("changelog")
    if "GITHUB_REF_NAME" not in text or "package.json" in text or not TAG_SHAPE.search(text):
        found.append("version-from-tag")
    for ref in action_refs(text):
        if ref.startswith("./"):
            continue
        if not SHA_PIN.search(ref):
            found.append("unpinned")
            break
    if alone_missing(text):
        found.append("alone")
    if locked_missing(text):
        found.append("locked")
    return found


def self_test(good: str) -> int:
    if problems(good):
        print("self-test: real workflow is not clean:", ", ".join(problems(good)))
        return 1
    no_tag = "\n".join(line for line in good.splitlines() if '"v*"' not in line and "'v*'" not in line)
    no_sum = "\n".join(
        line for line in good.splitlines() if "Get-FileHash" not in line and ".sha256" not in line
    )
    unpinned = good.replace("@fbc6f3992d24b796d5a048ff273f7fcc4a7b6c09", "@v5", 1)
    no_alone = good.replace("Self-test the exe alone", "Self-test the exe")
    no_sums = good.replace("SHA256SUMS", "SUMS")
    no_draft = good.replace("--draft", "")
    no_changelog = good.replace("CHANGELOG.md", "NOTES.md")
    unlocked = good.replace("--locked-mode", "")
    no_tag_version = good.replace("GITHUB_REF_NAME", "GITHUB_REF")
    loose_tag = good.replace("^v[0-9]+", "^v")
    failed = False
    samples = (
        ("tag-filter", no_tag),
        ("checksum", no_sum),
        ("unpinned", unpinned),
        ("alone", no_alone),
        ("sha256sums", no_sums),
        ("draft", no_draft),
        ("changelog", no_changelog),
        ("locked", unlocked),
        ("version-from-tag", no_tag_version),
        ("version-from-tag", loose_tag),
    )
    for code, sample in samples:
        got = problems(sample)
        if code not in got:
            print(f"self-test: expected {code}, got {got or 'nothing'}")
            failed = True
    if failed:
        return 1
    print("self-test passed")
    return 0


def version_problem() -> str | None:
    """The About tab shows the value the build injects. No release number is written into the source."""
    shown = APP_VERSION.read_text(encoding="utf-8")
    if "__APP_VERSION__" not in shown or re.search(r"""['"]\d+\.\d+\.\d+['"]""", shown):
        return "version-literal"
    return None


def main() -> int:
    if not WORKFLOW.is_file():
        print("tag-filter")
        print("checksum")
        return 1
    text = WORKFLOW.read_text(encoding="utf-8")
    if len(sys.argv) > 1 and sys.argv[1] == "--self-test":
        return self_test(text)
    found = problems(text)
    if CI_WORKFLOW.is_file():
        ci_text = CI_WORKFLOW.read_text(encoding="utf-8")
        if alone_missing(ci_text):
            found.append("ci-alone")
        if locked_missing(ci_text):
            found.append("ci-locked")
    problem = version_problem()
    if problem:
        found.append(problem)
    if found:
        print("release workflow check failed:", ", ".join(found))
        return 1
    print("release workflow ok")
    return 0


if __name__ == "__main__":
    sys.exit(main())
