#!/usr/bin/env python3
"""Fail when the Windows suite total is 0 or below the count recorded for main.

The recorded count is the integer in .github/windows-test-count.txt.
A pull request may run fewer tests on purpose when its body has a line that
starts with "Windows test count:" and gives a reason. A total of 0 still fails.

The body is read from the Actions event payload.

    python3 .agent/scripts/check_windows_test_count.py --total 473
    python3 .agent/scripts/check_windows_test_count.py --total 0
"""

import json
import os
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
COUNT_FILE = ROOT / ".github" / "windows-test-count.txt"
WAIVER = "Windows test count:"


def recorded() -> int:
    if not COUNT_FILE.is_file():
        print("windows-test-count.txt is missing")
        sys.exit(1)
    lines = [line.strip() for line in COUNT_FILE.read_text(encoding="utf-8").splitlines() if line.strip()]
    if len(lines) != 1 or not lines[0].isdigit():
        print("windows-test-count.txt must be one integer")
        sys.exit(1)
    return int(lines[0])


def body_from_event(path: str | None) -> str:
    if not path:
        return ""
    file = Path(path)
    if not file.is_file():
        return ""
    event = json.loads(file.read_text(encoding="utf-8"))
    pull = event.get("pull_request")
    if not isinstance(pull, dict):
        return ""
    return pull.get("body") or ""


def waived(body: str) -> bool:
    for line in body.splitlines():
        if line.startswith(WAIVER) and line[len(WAIVER) :].strip():
            return True
    return False


def check(total: int, body: str) -> int:
    if total == 0:
        print("Windows tests did not run: total is 0.")
        return 1
    expected = recorded()
    if total < expected and not waived(body):
        print(
            f"Only {total} tests ran; main recorded {expected}. "
            "A lower total needs a pull request body line that starts with "
            "'Windows test count:' and gives the reason."
        )
        return 1
    print(f"Windows test count ok: {total} (main recorded {expected}).")
    return 0


def main(argv: list[str]) -> int:
    if "--total" not in argv:
        print("pass --total N")
        return 1
    total = int(argv[argv.index("--total") + 1])
    if "--body" in argv:
        body = argv[argv.index("--body") + 1]
    else:
        event_path = None
        if "--event-file" in argv:
            event_path = argv[argv.index("--event-file") + 1]
        else:
            event_path = os.environ.get("GITHUB_EVENT_PATH")
        body = body_from_event(event_path)
    return check(total, body)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
