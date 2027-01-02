import { ThemeToggle } from './ThemeToggle';
import { useEffect, useRef, useState, useSyncExternalStore } from 'react';

import { api } from '../shared/api';

import type { Route, RouteSection } from '../shared/route';

import { AppMark } from '../shared/icons';

import { getVaultStatus, loadVaultStatus, subscribeVaultStatus } from '../shared/vaultStatus';

import { NotFound } from './NotFound';

import { flowOf, wizardFlowOf } from '../shared/steps';

import { useHashPath } from './useHashPath';

interface BooksSettings {
  kinds: { kind: string; label: string }[];
  /** BG-130: the business name typed during setup names the window when it is set. */
  current: { kind: string; taxYear: number; businessName?: string | null } | null;
}

/** "Sole proprietor · 2026" in the title bar, once the books exist. Empty until a read succeeds. */
function useBooksMeta(unlocked: boolean): { meta: string | null; kind: string | null } {
  const [meta, setMeta] = useState<string | null>(null);
  const [kind, setKind] = useState<string | null>(null);
  const [changes, setChanges] = useState(0);
  // BG-147: setup says when it has written the books, so the name shows without a reload.
  useEffect(() => {
    const onChange = () => setChanges((count) => count + 1);
    window.addEventListener('books-changed', onChange);
    return () => window.removeEventListener('books-changed', onChange);
  }, []);
  useEffect(() => {
    let active = true;
    api<BooksSettings>('/books/settings')
      .then((data) => {
        const current = data.current;
        if (!active) return;
        setKind(current?.kind ?? null);
        // BG-222: before the books exist the window is TrueBalance alone.
        if (!current) {
          document.title = 'TrueBalance';
          return;
        }
        const label = data.kinds.find((kind) => kind.kind === current.kind)?.label ?? current.kind;
        // BG-130: the business name the person typed during setup names the window; the entity line
        // is only the fallback for books that have no name yet.
        const name = current.businessName?.trim();
        const hasName = name !== undefined && name.length > 0;
        // BG-222: the window title names the business once the books are open; before setup it
        // is just TrueBalance. The app bar's meta line shows the same name.
        document.title = hasName ? `TrueBalance - ${name}` : 'TrueBalance';
        setMeta(`${hasName ? name : label} · ${current.taxYear}`);
      })
      .catch(() => {
        // No books yet, or the read failed: the title bar just leaves the meta out.
        // BG-222: and the window stays TrueBalance alone.
        if (active) document.title = 'TrueBalance';
      });
    return () => {
      active = false;
    };
    // BG-130: re-read when the books unlock, because that is when setup has just written the
    // business name: the title bar shows it without asking the person to restart the app.
  }, [unlocked, changes]);
  return { meta, kind };
}

/** The one-line explanation under the page heading, per menu section. */
const LEDE: Record<RouteSection, string> = {
  main: 'Your books and papers, kept on this computer.',
  setup: 'Set up and lock your books before you start.',
};

/** True when the key went into a field a person is typing in, so the screen must stay put. */
function isTyping(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  if (target.isContentEditable) return true;
  return target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.tagName === 'SELECT';
}

/** Layout, title bar, left menu and work canvas. It knows nothing about any particular screen. */
export function Shell({ routes }: { routes: readonly Route[] }) {
  const path = useHashPath();
  const books = useSyncExternalStore(subscribeVaultStatus, getVaultStatus, getVaultStatus);
  const { meta, kind } = useBooksMeta(books.unlocked);
  const [menuOpen, setMenuOpen] = useState(false);

  useEffect(() => {
    void loadVaultStatus();
  }, []);

  // An unknown kind hides nothing.
  const sorted = routes.filter((route) => !route.books || !kind || route.books.includes(kind)).sort((a, b) => a.order - b.order);
  const current = sorted.find((route) => route.path === path);
  const main = sorted.filter((route) => route.section === 'main');
  const setup = sorted.filter((route) => route.section === 'setup');
  // First-run order: the setup screen with the lowest order sets the books up, the one flagged lockScreen locks them.
  const booksRoute = setup[0];
  const lockRoute = setup.find((route) => route.lockScreen) ?? setup[setup.length - 1] ?? booksRoute;

  useEffect(() => {
    if (!books.loaded || !booksRoute) return;
    // Setup is one path: pick the books, then lock them with a passphrase and write the
    // recovery code down. The lock screen has to stay reachable before the vault exists,
    // or the passphrase could never be set and setup could never finish.
    if (!books.created && current?.path !== booksRoute.path && current?.path !== lockRoute?.path) {
      window.location.hash = booksRoute.path;
    } else if (books.created && !books.unlocked && !books.keepScreen && current?.path !== lockRoute?.path) {
      window.location.hash = lockRoute?.path;
    }
  }, [books, booksRoute, lockRoute, current]);

  // BG-130: the numbered flow is the wizard, not the whole menu section. Settings, Templates and
  // Choose a folder are menu screens, so they are not a step and have no Continue of their own.
  const sectionFlow = current ? flowOf(routes, current.section) : [];
  const flow = current ? wizardFlowOf(routes, current.section) : [];
  const flowIndex = flow.findIndex((route) => route.path === path);
  const next = flowIndex >= 0 ? flow[flowIndex + 1] : undefined;
  const homeRoute = sorted.find((route) => route.path === '/') ?? sorted[0];
  const continueTo = next ?? (current?.section === 'setup' && homeRoute && homeRoute.path !== path ? homeRoute : undefined);
  const sectionIndex = sectionFlow.findIndex((route) => route.path === path);
  const back = sectionIndex > 0 ? sectionFlow[sectionIndex - 1] : sorted[0]?.path === path ? undefined : sorted[0];

  useEffect(() => {
    if (!back) return undefined;
    const onKey = (event: KeyboardEvent) => {
      // Escape backs out of a screen, but never out of a field someone is typing in.
      if (event.key !== 'Escape' || isTyping(event.target)) return;
      window.location.hash = back.path;
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [back]);

  // The top bar wraps to two rows on some window sizes; the side menu sticks below whatever height it has.
  const bar = useRef<HTMLElement>(null);
  useEffect(() => {
    const el = bar.current;
    if (!el || typeof ResizeObserver === 'undefined') return undefined;
    const watch = new ResizeObserver(() => el.parentElement?.style.setProperty('--bar-h', `${el.offsetHeight}px`));
    watch.observe(el);
    return () => watch.disconnect();
  }, []);

  const Screen = current?.component;

  return (
    <div className="app">
      <header className="titlebar" ref={bar}>
        <div className="brand">
          <AppMark />
          <span className="brand-name">TrueBalance</span>
          {meta && <span className="brand-meta mono">{meta}</span>}
        </div>
        <div className="chips" role="group" aria-label="Status">
          <span className="chip">
            <span className="dot dot-ok" />
            Offline · books stay on this PC
          </span>
          <span className="chip">
            <span className={books.unlocked ? 'dot dot-ok' : 'dot dot-locked'} />
            {books.unlocked ? 'Books unlocked' : 'Books locked'}
          </span>
        </div>
        <ThemeToggle />
        <button type="button" className="menu-btn" aria-expanded={menuOpen} onClick={() => setMenuOpen((open) => !open)}>
          Menu
        </button>
      </header>

      <nav aria-label="Menu" className={menuOpen ? 'menu open' : 'menu'} onClick={() => setMenuOpen(false)}>
        {/* The open menu covers the Menu button on small windows. Any click in here closes it. */}
        <button type="button" className="btn btn-quiet menu-close">
          Close
        </button>
        <ol>
          {main.map((route) => (
            <MenuItem key={route.path} route={route} current={route.path === path} />
          ))}
          {setup.length > 0 && <li className="menu-group">Setup</li>}
          {setup.map((route) => (
            <MenuItem key={route.path} route={route} current={route.path === path} />
          ))}
        </ol>
      </nav>

      <div className="canvas">
        {flow.length > 1 && current?.wizard === true && (
          <ol className="steps" aria-label="Steps in this section">
            {flow.map((route) => (
              <li key={route.path}>
                <a href={`#${route.path}`} aria-current={route.path === path ? 'step' : undefined}>
                  {route.label}
                </a>
              </li>
            ))}
          </ol>
        )}
        {current && (
          <div className="page-head">
            <h1 className="page-title">{current.label}</h1>
            <p className="page-lede">{LEDE[current.section]}</p>
          </div>
        )}
        <section className="panel" aria-label="Screen">
          <main>{Screen ? <Screen routes={sorted} /> : <NotFound />}</main>
          {current?.footer && (
            <footer className="panel-foot">
              <span>Stored: this PC, encrypted</span>
              {current.footer.networkCalls !== undefined && <span>Network calls: {current.footer.networkCalls}</span>}
              {current.footer.note && <span>{current.footer.note}</span>}
            </footer>
          )}
        </section>
        <div className="actionbar">
          {back && (
            <a className="btn btn-quiet" href={`#${back.path}`}>
              Back{flowIndex > 0 ? ` to ${back.label}` : ''}
            </a>
          )}
          <div className="action-right">
            <span className="kbd-hints mono">Tab moves · Enter opens{back ? ' · Esc back' : ''}</span>
            {continueTo && (
              // BG-210: a real button, so keyboard and role-based navigation reach the
              // last setup step. As an anchor it was clickable but had no button role.
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => {
                  window.location.hash = continueTo.path;
                }}
              >
                Continue: {continueTo.label}
              </button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

function MenuItem({ route, current }: { route: Route; current: boolean }) {
  const Icon = route.icon;
  const Badge = route.badge;
  return (
    <li>
      <a href={`#${route.path}`} className="menu-item" aria-current={current ? 'page' : undefined}>
        <Icon />
        <span className="menu-label">{route.label}</span>
        {Badge ? <Badge /> : null}
      </a>
    </li>
  );
}
