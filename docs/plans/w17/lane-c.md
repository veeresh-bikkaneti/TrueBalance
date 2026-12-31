# W17 lane C: platform status section

Mockup: docs/mockups/w17-platform-status.html (built by e1083200).

## Counting rule
- A row counts when it is not tagged `Plan: Later` (the tag may sit in any column).
- Done = box checked (`[x]`) or status column `Done` (parseBacklog `done`).
- Android row = gap text starts `Android:`. Android rows are ordinary `- [ ]` rows; none sit in a table without a box.
- Expected Android launch rows (non-Later, open): TD-186, TD-187, TD-188, TD-190, TD-191, TD-192, TD-193 (7). TD-189, TD-194 and BG-389 are `Plan: Later`.

## Findings that differ from the pack (not changed by hand)
- TD-097 and TD-098 are already `[x]`. The pack's open-launch list and the Scope baseline's "Open:" list name them; the file does not. `plain-names.json` leaves them out.
- The mockup's Windows numbers (298 delivered, 10 left) are typed values. The page must use the computed counts.

## Steps
1. parseBacklog: `platform` field on each Row. [done]
2. `site/roadmap/src/content/plain-names.json`: open launch and open Android rows. [done]
3. `site/roadmap/src/data/platformStatus.ts`: counts per platform, open rows, plain name with fallback. [done]
4. Test `site/roadmap/tests/platformStatus.test.ts` on the real backlog.md. [done: 8 tests, page-vs-script included]
5. Board page section (Donut, stacked stage bar, what is left by plain name, Tech ids and chips, shared release slot from mission.json). [not started]
6. `.agent/scripts/roadmap_counts.py`: print and rewrite the Windows and Android Scope baseline lines; test on a copy. [not started]
7. Page-vs-script count test. [not started]
8. Wiki lines for each module touched. [not started]

## Resume
Remaining: the real backlog.md Scope lines are old text. After the integration branch lands TD-097 and TD-098, run `python .agent/scripts/roadmap_counts.py` from the repo root. Checks: `npx vitest run` in `site/roadmap`, `npx tsc -b`, `python .agent/scripts/wiki_lint.py`.
