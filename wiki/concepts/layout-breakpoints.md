---
checked:
  OfflineCPA/frontend/src/shared/theme.css: b47b4260b445d0226a0856ccda1606168f0ff73f
  OfflineCPA/frontend/scripts/layout-check.mjs: fd8daddb67dc9cf2389e9dcb73ef302cd5df94af
  OfflineCPA/frontend/package.json: 832bdae35ae6cec8a1c056d6703c16223d5baa23
---

# Layout breakpoints

Small windows use two cuts, and both live in one file. `--bp-tablet` is 768px and `--bp-nav` is 860px. A media query cannot read a custom property, so the `@media` blocks in that file are the copy that actually runs (repo: OfflineCPA/frontend/src/shared/theme.css#L27-L29) (repo: OfflineCPA/frontend/src/shared/theme.css#L132-L142).

Below 861px the left rail becomes the Menu drawer. Below 768px that drawer fills the window. Wide tables scroll inside `.table-scroll`. The page itself does not grow sideways (repo: OfflineCPA/frontend/src/shared/theme.css#L128-L130).

Buttons, fields and summaries stay at least 44px tall. Plain buttons inherit the body font, so they do not drop to the browser's smaller default (repo: OfflineCPA/frontend/src/shared/theme.css#L124-L126).

`npm run test:layout` opens every screen at 1440, 1024, 768, 480 and 390. It fails when the page is wider than the window, when two controls overlap, when a target is under 44px, or when text is under 14px (repo: OfflineCPA/frontend/scripts/layout-check.mjs#L1-L6) (repo: OfflineCPA/frontend/package.json#L11). The shell that hosts these screens is [[frontend-shell]].
