/* The shared header include for the screen demos: injects the same brand and nav the site
   app (site/roadmap) shows. No build step, no network calls — the marks are read from the
   page's own path. Demos link this file after shared/site.css:
   <link rel="stylesheet" href="../shared/site.css"><script src="../shared/header.js"></script> */
(function () {
  // The site is a project page (/TrueBalance/), so every link is built from this script's own
  // URL rather than the server root: .../TrueBalance/shared/header.js -> .../TrueBalance/
  var root = (function () {
    var el = document.currentScript;
    if (!el || !el.src) {
      var all = document.getElementsByTagName('script');
      for (var i = 0; i < all.length; i++) if (/shared\/header\.js/.test(all[i].src)) { el = all[i]; break; }
    }
    return el && el.src ? el.src.replace(/shared\/header\.js.*$/, '') : '/';
  })();
  var norm = function (pathname) {
    return pathname.replace(/(index)?\.html$/, '').replace(/\/$/, '');
  };
  function inject() {
    var links = [
      [root + 'roadmap/', 'Home'],
      [root + 'roadmap/board.html', 'Board'],
      [root + 'roadmap/map.html', 'Feature map'],
      [root + 'roadmap/demos.html', 'Screens'],
      [root + 'roadmap/road.html', 'Roadmap'],
    ];
    var mark = function (href) {
      return norm(new URL(href, location.href).pathname) === norm(location.pathname);
    };
    var bar = document.createElement('header');
    bar.className = 'tb-topbar';
    bar.innerHTML =
      '<a class="tb-brand" href="' + root + 'roadmap/"><svg viewBox="0 0 26 26" aria-hidden="true"><rect x="2" y="3" width="22" height="20" rx="3" fill="none" stroke="currentColor" stroke-width="2.4"/><path d="M2 10h22M2 16h22M10 3v20" stroke="currentColor" stroke-width="2"/></svg>TrueBalance</a>' +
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
