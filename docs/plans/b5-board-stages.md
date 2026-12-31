# B5: board stages (plan)

Brief: `docs/B5-board-live-stages-remote.md`. Mockup: `docs/mockups/board-stages.html` (owner's OK on the look comes with the PR merge). Branch `feat/board-live-stages`, FT-037.

## Stages

Five stages, in this order: New, In progress, PR, QA, Delivered.

## Statechart

States: New, In progress, PR, QA, Delivered. The page reads each ticket from main's backlog row plus the pull request list, so every transition is an event on a PR or on the row.

| From | Event | To |
|---|---|---|
| New | an open draft PR names the ticket | In progress |
| In progress | the draft is marked ready | PR |
| PR | the open PR gets the `qa` label | QA |
| QA | the `qa` label comes off, PR still open | PR (or In progress if still a draft) |
| any | a merged PR names the ticket in its title or head branch, no part mark there | Delivered |
| any | the row is ticked on main | Delivered |
| any | a PR closes unmerged | no change (ignored) |

## The rule

Checks run in this order: Delivered, QA, PR, In progress, New. Each check looks at all PRs; the first match wins. The newest PR that matches the winning stage picks the link.

- **Naming.** An id names a ticket when it appears as a whole word, in any case, in the PR title, body or head branch. `TD-03` never matches `TD-038`.
- **Delivered.** The row is ticked on main, or a merged PR names the id in its title or head branch and no title or head-branch mention of that id is marked part. A body-only mention never delivers. A part mark is `part` or `partial` right after the id (`/^[ \t),;:(\u2013-]*part(?:ial)?\b/i`) or right before it (`/\bpart(?:ial)?(?:[ \t]+of)?[ \t(:\u2013-]*$/i`).
- **QA.** An open PR names the id and carries the `qa` label, draft or not.
- **PR.** An open, non-draft PR names the id, with no `qa` label.
- **In progress.** An open draft PR names the id.
- **New.** None of the above. Closed unmerged PRs are ignored.

## Votes (from the launch brief, not re-run here)

- Check order: 2-1 for the order above.
- Part scope: title-only won 2-1. Overruled at first, because locked Decision 2 named tickets in the body too. Then amended by the owner (Decision 2): Delivered reads only the PR title and head branch, so a body-only mention never delivers and a part mark there blocks delivery. Body mentions still count for In progress, PR and QA on open PRs.

## Data and cache

- One pulls call, as before: `state=all`, now `per_page=100`. Fields read: `draft`, `labels`, `body`, `head.ref` (no extra API calls per ticket).
- New sessionStorage key `tb.pulls.v2`, so a copy cached in the old, narrower shape is never read. The 15-minute TTL, ETag revalidation and the rate-limit gate are unchanged.
- A failed cache write is swallowed by `writeEntry`; the page still shows the pulls.

## Fallback

When the pulls call fails (no copy, or the budget is spent), the page shows "Live stages unavailable, showing main" and maps the backlog's own status: Backlog and Ready = New, In progress = In progress, In review = PR, Done = Delivered.

## Display

- Product view: counts per stage in plain words, for example "3 in progress, 0 in PR, 0 in QA, 41 delivered, 12 new".
- Tech view: five columns. Each card shows its stage and, when a PR is behind it, a link to that PR.
- The release meter, the donut and the roadmap counts stay as they are (they count ticked rows on main).

## Risks and open items

- The pulls call reads the newest 100 PRs. A ticket whose only PR is older than that falls back to its row.
- The cached pulls payload now includes PR bodies and can be large. If storage is full, the cache write fails silently and the page reads GitHub again next load.
- The rule's real-data check (every unticked row that comes out Delivered, and the PR responsible) is in the PR description once run.
