/* The shared header include for the screen demos: injects the same brand and nav the site
   app (site/roadmap) shows. No build step, no network calls — the marks are read from the
   page's own path. Demos link this file after shared/site.css:
   <link rel="stylesheet" href="../shared/site.css"><script src="../shared/header.js"></script> */
(function () {
  function inject() {
    var links = [
      ['/roadmap/', 'Home'],
      ['/roadmap/board.html', 'Board'],
      ['/roadmap/map.html', 'Feature map'],
      ['/roadmap/demos.html', 'Screens'],
      ['/roadmap/road.html', 'Roadmap'],
    ];
    var mark = function (href) {
      return location.pathname === href || location.pathname.replace(/\.html$/, '') === href.replace(/\.html$/, '');
    };
    var bar = document.createElement('header');
    bar.className = 'tb-topbar';
    bar.innerHTML =
      '<a class="tb-brand" href="/roadmap/"><svg viewBox="0 0 26 26" aria-hidden="true"><rect x="2" y="3" width="22" height="20" rx="3" fill="none" stroke="currentColor" stroke-width="2.4"/><path d="M2 10h22M2 16h22M10 3v20" stroke="currentColor" stroke-width="2"/></svg>TrueBalance</a>' +
      '<span class="tb-note">free, offline bookkeeping</span>' +
      '<nav class="tb-nav" aria-label="Site">' +
      links
        .map(function (link) {
          return '<a href="' + link[0] + '"' + (mark(link[0]) ? ' aria-current="page"' : '') + '>' + link[1] + '</a>';
        })
        .join('') +
      '</nav>';
    document.body.insertBefore(bar, document.body.firstChild);
  }
  // The demos are headless HTML: the include runs before the body exists, so wait for it.
  if (document.body) inject();
  else document.addEventListener('DOMContentLoaded', inject);
})();
