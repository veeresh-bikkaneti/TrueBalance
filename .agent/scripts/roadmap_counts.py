#!/usr/bin/env python3
"""Recompute the Roadmap table in docs/backlog/backlog.md from the ticket rows.

The board is the source of truth: a chunk's count is the number of its tickets whose row says
Done (or whose box is checked) over the number of tickets it lists. This script rewrites the
`Done / total` column in place, so the roadmap table can never drift from the rows.

Run from the repo root:  python3 .agent/scripts/roadmap_counts.py [--check]

--check exits 1 when a rewrite is needed, and writes nothing.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

BOARD = Path("docs/backlog/backlog.md")

# A row: `- [ ] BG-211 | Could | ... | Status | seat | gap | evidence`
ROW = re.compile(r"^- \[(?P<box>[ xX])\] (?P<id>(?:FT|BG|TD)-\d+) \|(?P<rest>.*)$")
# A roadmap row: `| Wave | Chunk | Tickets | Done / total |`
LINE = re.compile(
    r"^\| (?P<wave>[^|]+?) \| (?P<chunk>[^|]+?) \| (?P<tickets>[^|]+?) \| (?P<count>[^|]*?) \|$"
)
TICKET = re.compile(r"(?:FT|BG|TD)-\d+")


def rows(text: str) -> dict[str, bool]:
    """Ticket id -> done. A checked box or a `Done` status both count, as the Pages board reads them."""
    found: dict[str, bool] = {}
    for line in text.splitlines():
        match = ROW.match(line)
        if not match:
            continue
        fields = ["", *match.group("rest").split(" | ")]
        status = fields[4].strip() if len(fields) > 4 else ""
        found[match.group("id")] = match.group("box") != " " or status == "Done"
    return found


def later_ids(text: str) -> list[str]:
    """Every row the board marks Later, by its own `Plan: Later` tag."""
    ids: list[str] = []
    for line in text.splitlines():
        match = ROW.match(line)
        if match and "Plan: Later" in line:
            ids.append(match.group("id"))
    return ids


def rebuild(text: str) -> tuple[str, list[str]]:
    done = rows(text)
    later = later_ids(text)
    totals = {"done": sum(1 for value in done.values() if value), "all": len(done)}
    out: list[str] = []
    problems: list[str] = []
    for line in text.splitlines():
        match = LINE.match(line)
        if not match or match.group("wave") in {"Wave", "---"}:
            out.append(line)
            continue
        tickets = TICKET.findall(match.group("tickets"))
        if not tickets:
            if "Later" in match.group("chunk") and "Plan: Later" in match.group("tickets"):
                done_count = sum(1 for ticket in later if done.get(ticket))
                out.append(line[: match.start("count")] + f"{done_count} / {len(later)}" + line[match.end("count") :])
            else:
                out.append(line)  # the A3 in-progress row and the QA row carry no tickets
            continue
        unknown = [ticket for ticket in tickets if ticket not in done]
        if unknown:
            problems.append(f"{match.group('chunk').strip()}: {', '.join(unknown)} is not a row on this board")
        done_count = sum(1 for ticket in tickets if done.get(ticket))
        out.append(line[: match.start("count")] + f"{done_count} / {len(tickets)}" + line[match.end("count") :])
    shipped = next((index for index, line in enumerate(out) if "every Done row" in line), None)
    if shipped is not None:
        line = out[shipped]
        match = LINE.match(line)
        if match:
            out[shipped] = line[: match.start("count")] + f"{totals['done']} / {totals['all']}" + line[match.end("count") :]
    return "\n".join(out) + ("\n" if text.endswith("\n") else ""), problems


def main() -> int:
    text = BOARD.read_text(encoding="utf-8")
    rebuilt, problems = rebuild(text)
    for problem in problems:
        print(f"roadmap_counts: {problem}", file=sys.stderr)
    changed = rebuilt != text
    if "--check" in sys.argv:
        if changed:
            print("roadmap_counts: the Roadmap table is stale; run python3 .agent/scripts/roadmap_counts.py", file=sys.stderr)
        return 1 if changed or problems else 0
    if changed:
        BOARD.write_text(rebuilt, encoding="utf-8", newline="")
        print("roadmap_counts: rewrote the Roadmap table from the rows.")
    else:
        print("roadmap_counts: the Roadmap table already matches the rows.")
    return 1 if problems else 0


if __name__ == "__main__":
    raise SystemExit(main())
