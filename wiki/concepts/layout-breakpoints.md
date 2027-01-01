---
checked:
  OfflineCPA/frontend/src/shared/theme.css: 9710e51b8d4d2a257809477d2eec494805abc013
  OfflineCPA/frontend/scripts/layout-check.mjs: f3c6ee6ffdb35ac76c6a3ba4a6749bf85cd020ed
  OfflineCPA/frontend/package.json: 4be5d9123b28428ffe5da78e8db3a73dc6c7c3ea
  .github/workflows/ci.yml: e53c64207f6b8827f6c14bf62860530f7e93c1eb
  OfflineCPA/frontend/scripts/layout-seed.mjs: 1a3534c1bfc97d049f5cccf88dff6a787ccace80
---

# Layout breakpoints

Small windows use two cuts, and both live in one file. `--bp-tablet` is 768px and `--bp-nav` is 860px. A media query cannot read a custom property, so the `@media` blocks in that file are the copy that actually runs (repo: OfflineCPA/frontend/src/shared/theme.css#L28-L30) (repo: OfflineCPA/frontend/src/shared/theme.css#L148-L176).

Below 861px the left rail becomes the Menu drawer. Below 768px that drawer fills the window. Wide tables scroll inside `.table-scroll`. The page itself does not grow sideways (repo: OfflineCPA/frontend/src/shared/theme.css#L144-L146).

Buttons, fields and summaries stay at least 44px tall. Plain buttons inherit the body font, so they do not drop to the browser's smaller default (repo: OfflineCPA/frontend/src/shared/theme.css#L138-L141).

`npm run test:layout` opens every screen at 1440, 1024, 768, 480 and 390. It fails when the page is wider than the window, when two controls overlap, when a target is under 44px, or when text is under 14px (repo: OfflineCPA/frontend/scripts/layout-check.mjs#L1-L7) (repo: OfflineCPA/frontend/package.json#L12). It also fails when a screen cannot load its data, when a tab button is missing, when content runs off its panel, when the header is over 120px on a phone, or when the open menu has no usable Close button. It needs real data, so CI starts a throwaway backend and seeds synthetic books first (repo: .github/workflows/ci.yml#L46-L64) (repo: OfflineCPA/frontend/scripts/layout-seed.mjs#L1-L83).

On a phone the header keeps the name and Menu on one row with the two status labels under it. The open drawer covers the Menu button, so it carries its own Close button.

The shell that hosts these screens is [[frontend-shell]].
