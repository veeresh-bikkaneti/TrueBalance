#!/usr/bin/env python3
"""Fail when a shipped claim in docs/trust.md has no test in OfflineCPA/tests.

Each heading is one claim. A shipped claim has one or more lines
`Test: Class.Method` whose method exists on that class. A claim that is not
shipped is a line that is exactly `planned`. A shipped-sounding claim tagged
only [Inferred] fails.

    python3 .agent/scripts/check_trust_claims.py
    python3 .agent/scripts/check_trust_claims.py --text "## Books\nEncrypted.\n"
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TRUST = ROOT / "docs" / "trust.md"
TESTS = ROOT / "OfflineCPA" / "tests"
HEADING = re.compile(r"(?m)^#{2,3} .+")
TEST_LINE = re.compile(r"^Test:\s+([A-Za-z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)\s*$")
CLASS_LINE = re.compile(r"(?m)^(?:[\w \t]+)?\bclass\s+(\w+)\b")
SKIP = {"bin", "obj"}


def test_index() -> dict[str, str]:
    found: dict[str, str] = {}
    for path in TESTS.rglob("*.cs"):
        if SKIP.intersection(path.parts):
            continue
        found[str(path)] = path.read_text(encoding="utf-8")
    return found


def method_exists(index: dict[str, str], class_name: str, method_name: str) -> bool:
    method = re.compile(
        rf"(?m)^\s*public\s+(?:async\s+)?[\w<>,\.\[\]\?]+\s+{re.escape(method_name)}\s*\("
    )
    for text in index.values():
        starts = list(CLASS_LINE.finditer(text))
        for index_at, match in enumerate(starts):
            if match.group(1) != class_name:
                continue
            end = starts[index_at + 1].start() if index_at + 1 < len(starts) else len(text)
            if method.search(text[match.start() : end]):
                return True
    return False


def problems(text: str, index: dict[str, str]) -> list[str]:
    found: list[str] = []
    headings = list(HEADING.finditer(text))
    if not headings:
        return ["docs/trust.md has no claims"]
    for at, heading in enumerate(headings):
        title = heading.group(0).lstrip("#").strip()
        end = headings[at + 1].start() if at + 1 < len(headings) else len(text)
        body = text[heading.end() : end]
        tests = []
        planned = False
        for line in body.splitlines():
            stripped = line.strip()
            if stripped == "planned":
                planned = True
            matched = TEST_LINE.match(stripped)
            if matched:
                tests.append((matched.group(1), matched.group(2)))
        inferred_only = "[Inferred" in body and not tests
        if inferred_only:
            found.append(f"shipped-sounding claim tagged only [Inferred]: {title}")
            continue
        if planned and not tests:
            continue
        if not tests:
            found.append(f"shipped claim has no test: {title}")
            continue
        for class_name, method_name in tests:
            if not method_exists(index, class_name, method_name):
                found.append(f"test not in OfflineCPA/tests: {class_name}.{method_name}")
    return found


def main(argv: list[str]) -> int:
    if "--text" in argv:
        text = argv[argv.index("--text") + 1]
    else:
        if not TRUST.is_file():
            print("docs/trust.md is missing")
            return 1
        text = TRUST.read_text(encoding="utf-8")
    found = problems(text, test_index())
    if found:
        print("trust claims check failed:")
        for item in found:
            print(f"- {item}")
        return 1
    print("trust claims ok")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
