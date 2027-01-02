#!/usr/bin/env python3
"""Fail when a model name appears in the agent rules, personas or prompts.

Scans AGENTS.md, .agent/agents/*.md, .agent/prompts/*.md and .agent/rules/*.md,
case-insensitive. "Claude Code" and `model: inherit` pass. Also fails when a
`model:` frontmatter value is anything other than inherit, and when the
orchestrator persona's "## Available agents" section names an agent that has
no file in .agent/agents/.

    python3 .agent/scripts/check_no_model_names.py
    python3 .agent/scripts/check_no_model_names.py --root /path/to/repo

Names are built from pieces so this file carries no model name literal.
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

FAMILIES = ["op" + "us", "son" + "net", "hai" + "ku", "myth" + "os", "fa" + "ble"]
VENDORS = [
    "gem" + "ini",
    "ll" + "ama",
    "mis" + "tral",
    "mix" + "tral",
    "gr" + "ok",
    "deep" + "seek",
    "qw" + "en",
    "chat" + "gpt",
]
CLAUDE = "cla" + "ude"
GPT = "gp" + "t"

PATTERNS = [
    (
        "model name with version",
        re.compile(r"\b(?:%s)[-_ ]?v?\d" % "|".join(FAMILIES), re.IGNORECASE),
    ),
    ("bare model family", re.compile(r"\b(?:%s)\b" % "|".join(FAMILIES), re.IGNORECASE)),
    (
        "model family",
        re.compile(r"\b%s[-_ ]?(?:v?\d|%s|instant)" % (CLAUDE, "|".join(FAMILIES)), re.IGNORECASE),
    ),
    ("gpt model", re.compile(r"\b%s(?:\b|[-_ ]?\d)" % GPT, re.IGNORECASE)),
    ("vendor model", re.compile(r"\b(?:%s)(?:[-_ ]?v?\d+)?(?![a-z])" % "|".join(VENDORS), re.IGNORECASE)),
    ("o-series id", re.compile(r"\bo[134](?:-(?:mini|pro|preview))?\b", re.IGNORECASE)),
]

FRONTMATTER_MODEL = re.compile(r"^model:\s*(.*?)\s*$")
AGENT_NAME = re.compile(r"^[a-z0-9][a-z0-9-]*$")
BACKTICK = re.compile(r"`([^`]+)`")


def scan_files(root: Path) -> list[Path]:
    files = []
    agents_md = root / "AGENTS.md"
    if agents_md.is_file():
        files.append(agents_md)
    for folder in ("agents", "prompts", "rules"):
        files.extend(sorted((root / ".agent" / folder).glob("*.md")))
    return files


def text_hits(path: Path, root: Path) -> list[str]:
    hits = []
    rel = path.relative_to(root).as_posix()
    lines = path.read_text(encoding="utf-8").splitlines()
    for number, line in enumerate(lines, start=1):
        for label, pattern in PATTERNS:
            if pattern.search(line):
                hits.append(f"{rel}:{number}: {label}: {line.strip()[:120]}")
    return hits


def frontmatter_hits(path: Path, root: Path) -> list[str]:
    hits = []
    rel = path.relative_to(root).as_posix()
    lines = path.read_text(encoding="utf-8").splitlines()
    if not lines or lines[0].strip() != "---":
        return hits
    for number, line in enumerate(lines[1:], start=2):
        if line.strip() == "---":
            break
        match = FRONTMATTER_MODEL.match(line)
        if match and match.group(1).strip("'\"") != "inherit":
            hits.append(f"{rel}:{number}: model frontmatter must be inherit: {line.strip()[:120]}")
    return hits


def available_agents_hits(root: Path) -> list[str]:
    orchestrator = root / ".agent" / "agents" / "orchestrator.md"
    rel = orchestrator.relative_to(root).as_posix()
    if not orchestrator.is_file():
        return [f"{rel}:1: orchestrator persona is missing"]
    lines = orchestrator.read_text(encoding="utf-8").splitlines()
    start = None
    for number, line in enumerate(lines, start=1):
        if line.strip() == "## Available agents":
            start = number
            break
    if start is None:
        return [f"{rel}:1: the '## Available agents' section is missing"]
    hits = []
    for index in range(start, len(lines)):
        line = lines[index]
        if line.startswith("## "):
            break
        for name in BACKTICK.findall(line):
            if not AGENT_NAME.match(name):
                continue
            if not (root / ".agent" / "agents" / f"{name}.md").is_file():
                hits.append(f"{rel}:{index + 1}: agent `{name}` has no .agent/agents/{name}.md")
    return hits


def run(root: Path) -> list[str]:
    hits = []
    for path in scan_files(root):
        hits.extend(text_hits(path, root))
        if path.parent.name in ("agents", "prompts"):
            hits.extend(frontmatter_hits(path, root))
    hits.extend(available_agents_hits(root))
    return hits


def main(argv: list[str]) -> int:
    root = ROOT
    if "--root" in argv:
        root = Path(argv[argv.index("--root") + 1]).resolve()
    hits = run(root)
    for hit in hits:
        print(hit)
    if hits:
        print(f"model name check failed: {len(hits)} hit(s)")
        return 1
    print("model name check ok")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
