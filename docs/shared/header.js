/* The shared header include for the screen demos: injects the same brand, nav and phone Menu the
   site app (site/roadmap) shows. No build step, no network calls. The links are built from this
   script's own URL, so they work from any folder. Demos link this file after shared/site.css:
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
      [root, 'Home'],
      [root + 'screens/', 'Screens'],
      [root + 'features/', 'Feature map'],
      [root + 'board/', 'Board'],
      [root + 'roadmap/', 'Roadmap'],
    ];
    var mark = function (href) {
      return norm(new URL(href, location.href).pathname) === norm(location.pathname);
    };
    var bar = document.createElement('header');
    bar.className = 'tb-topbar';
    bar.innerHTML =
      '<div class="tb-brandrow"><a class="tb-brand" href="' + root + '"><svg viewBox="0 0 26 26" aria-hidden="true"><rect x="2" y="3" width="22" height="20" rx="3" fill="none" stroke="currentColor" stroke-width="2.4"/><path d="M2 10h22M2 16h22M10 3v20" stroke="currentColor" stroke-width="2"/></svg>TrueBalance</a>' +
      '<button type="button" class="tb-menu" aria-expanded="false" aria-controls="tb-menu">Menu</button></div>' +
      '<nav class="tb-nav" id="tb-menu" aria-label="Site" data-open="false">' +
      links
        .map(function (link) {
          return '<a href="' + link[0] + '"' + (mark(link[0]) ? ' aria-current="page"' : '') + '>' + link[1] + '</a>';
        })
        .join('') +
      '</nav>';
    document.body.insertBefore(bar, document.body.firstChild);
    var button = bar.querySelector('.tb-menu');
    var nav = bar.querySelector('.tb-nav');
    var setOpen = function (open) {
      nav.setAttribute('data-open', open ? 'true' : 'false');
      button.setAttribute('aria-expanded', open ? 'true' : 'false');
    };
    button.addEventListener('click', function () {
      setOpen(nav.getAttribute('data-open') !== 'true');
    });
    // Escape closes the menu and puts focus back on its button.
    bar.addEventListener('keydown', function (event) {
      if (event.key === 'Escape' && nav.getAttribute('data-open') === 'true') {
        setOpen(false);
        button.focus();
      }
    });
  }
  // The demos are headless HTML: the include runs before the body exists, so wait for it.
  if (document.body) inject();
  else document.addEventListener('DOMContentLoaded', inject);
})();
