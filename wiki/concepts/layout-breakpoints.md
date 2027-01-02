---
checked:
  OfflineCPA/frontend/src/shared/theme.css: e6e8b40c8f7c3e86d533bd87184dc7b9a90c577e
  OfflineCPA/frontend/scripts/layout-check.mjs: 72c3fab434636034223d91405a0e2343a01d29fd
  OfflineCPA/frontend/package.json: 4be5d9123b28428ffe5da78e8db3a73dc6c7c3ea
  .github/workflows/ci.yml: 330c5fb04e2a06cc9e1f11e8376ac679b0ba1d81
  OfflineCPA/frontend/scripts/layout-seed.mjs: 22877bb461b50cb5b44e5af0e4aefd86c89e8bc5
---

# Layout breakpoints

Small windows use two cuts, and both live in one file. `--bp-tablet` is 768px and `--bp-nav` is 860px. A media query cannot read a custom property, so the `@media` blocks in that file are the copy that actually runs (repo: OfflineCPA/frontend/src/shared/theme.css#L28-L30) (repo: OfflineCPA/frontend/src/shared/theme.css#L148-L176).

Below 861px the left rail becomes the Menu drawer. Below 768px that drawer fills the window. Wide tables scroll inside `.table-scroll`. The page itself does not grow sideways (repo: OfflineCPA/frontend/src/shared/theme.css#L144-L146).

Buttons, fields and summaries stay at least 44px tall. Plain buttons inherit the body font, so they do not drop to the browser's smaller default (repo: OfflineCPA/frontend/src/shared/theme.css#L138-L141).

`npm run test:layout` opens every screen at 1440, 1024, 768, 480 and 390. It fails when the page is wider than the window, when two controls overlap, when a target is under 44px, or when text is under 14px (repo: OfflineCPA/frontend/scripts/layout-check.mjs#L1-L8) (repo: OfflineCPA/frontend/package.json#L12). It also fails when a screen cannot load its data, when a tab button is missing, when content runs off its panel, when the header is over 120px on a phone, or when the open menu has no usable Close button. It needs real data, so CI starts a throwaway backend and seeds synthetic books first (repo: .github/workflows/ci.yml#L46-L64) (repo: OfflineCPA/frontend/scripts/layout-seed.mjs#L1-L85).

On a phone the header keeps the name and Menu on one row with the two status labels under it. The open drawer covers the Menu button, so it carries its own Close button.

The shell that hosts these screens is [[frontend-shell]].
