---
description: Lessons log. Short, dated entries about mistakes and what now stops them.
---

# /lessons-log - Lessons

$ARGUMENTS

---

## Purpose

Read before a change. After a correction, fix the mistake and add one row. If a rule with nothing enforcing it is broken again, enforce it at a higher level (see "Rules and what enforces them" in `AGENTS.md`).

---

## Log

| Date | Lesson | Enforced by |
|---|---|---|
| 2026-12-27 | `site/roadmap/src/content/mission.json` cites `docs/trust.md` by line number. An added line above a cited range moves the citation. | `mission.test.ts` checks the range exists and is not blank; the rest is judgment. |
