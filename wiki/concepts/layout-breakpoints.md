---
checked:
  OfflineCPA/frontend/src/shared/theme.css: 04b99d58708dc23ef270d6ba03c4b1f594bf05f3
  OfflineCPA/frontend/scripts/layout-check.mjs: ee545f48337ff3549f441a7ea68907a701b44de9
  OfflineCPA/frontend/package.json: 832bdae35ae6cec8a1c056d6703c16223d5baa23
  .github/workflows/ci.yml: 4834801a7a51a159752677e801c4606037f1022d
  OfflineCPA/frontend/scripts/layout-seed.mjs: a29aa8e4be7150149d0a24c2d113a51bc6ee85ec
---

# Layout breakpoints

Small windows use two cuts, and both live in one file. `--bp-tablet` is 768px and `--bp-nav` is 860px. A media query cannot read a custom property, so the `@media` blocks in that file are the copy that actually runs (repo: OfflineCPA/frontend/src/shared/theme.css#L27-L29) (repo: OfflineCPA/frontend/src/shared/theme.css#L133-L152).

Below 861px the left rail becomes the Menu drawer. Below 768px that drawer fills the window. Wide tables scroll inside `.table-scroll`. The page itself does not grow sideways (repo: OfflineCPA/frontend/src/shared/theme.css#L129-L131).

Buttons, fields and summaries stay at least 44px tall. Plain buttons inherit the body font, so they do not drop to the browser's smaller default (repo: OfflineCPA/frontend/src/shared/theme.css#L125-L128).

`npm run test:layout` opens every screen at 1440, 1024, 768, 480 and 390. It fails when the page is wider than the window, when two controls overlap, when a target is under 44px, or when text is under 14px (repo: OfflineCPA/frontend/scripts/layout-check.mjs#L1-L7) (repo: OfflineCPA/frontend/package.json#L11). It also fails when a screen cannot load its data, when a tab button is missing, when content runs off its panel, when the header is over 120px on a phone, or when the open menu has no usable Close button. It needs real data, so CI starts a throwaway backend and seeds synthetic books first (repo: .github/workflows/ci.yml#L46-L64) (repo: OfflineCPA/frontend/scripts/layout-seed.mjs#L1-L31).

On a phone the header keeps the name and Menu on one row with the two status labels under it. The open drawer covers the Menu button, so it carries its own Close button.

The shell that hosts these screens is [[frontend-shell]].
