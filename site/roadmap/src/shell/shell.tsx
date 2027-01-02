import { createContext, useContext, useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { rateLimitResetAt, REPO_PAGE, TRUST_PAGE } from '../data/loadSite';
import { siteUrl } from './site';
import { refreshSiteData } from './useSiteData';

/**
 * The view state: Product or Tech. One switch on the pages that have a Tech view, remembered
 * across pages and visits in localStorage. Tech view is the only place a ticket ID, an FT- number,
 * a count or a PR link may render.
 */
type ViewState = { tech: boolean; setTech: (tech: boolean) => void };

const ViewContext = createContext<ViewState>({ tech: false, setTech: () => {} });

const KEY = 'tb.view';

const storedView = (): string | null => {
  try {
    return globalThis.localStorage?.getItem(KEY) ?? null;
  } catch {
    return null;
  }
};

export function ViewProvider({ children }: { children: ReactNode }) {
  const [tech, setTechState] = useState(() => storedView() === 'tech');
  const setTech = (value: boolean) => {
    setTechState(value);
    try {
      globalThis.localStorage?.setItem(KEY, value ? 'tech' : 'product');
    } catch {
      // A blocked storage loses only the memory of the switch.
    }
  };
  return <ViewContext.Provider value={{ tech, setTech }}>{children}</ViewContext.Provider>;
}

export const useView = () => useContext(ViewContext);

/** The five pages, in the order the header shows them. Paths are from the site root. */
const NAV = [
  ['', 'Home'],
  ['screens/', 'Screens'],
  ['features/', 'Feature map'],
  ['board/', 'Board'],
  ['roadmap/', 'Roadmap'],
] as const;

/**
 * The one header for every page: brand, the same nav, the same active state. Only a page with
 * `views` shows the Product and Tech switch; elsewhere a stored Tech view is ignored, so the page
 * never shows a switch it does not use. At 820px and below the nav and switch fold behind Menu.
 */
export function Header({ active, views = false }: { active: string; views?: boolean }) {
  const { tech, setTech } = useView();
  const showTech = views && tech;
  const [open, setOpen] = useState(false);
  const menuButton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    document.documentElement.dataset.view = showTech ? 'tech' : 'product';
  }, [showTech]);

  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key !== 'Escape' || !open) return;
    setOpen(false);
    menuButton.current?.focus();
  };

  return (
    <header className="topbar" onKeyDown={onKeyDown}>
      <div className="topbar__brand">
        <a className="brand" href={siteUrl('')}>
          <svg viewBox="0 0 26 26" aria-hidden="true">
            <rect x="2" y="3" width="22" height="20" rx="3" fill="none" stroke="currentColor" strokeWidth="2.4" />
            <path d="M2 10h22M2 16h22M10 3v20" stroke="currentColor" strokeWidth="2" />
          </svg>
          TrueBalance
        </a>
        <button
          ref={menuButton}
          type="button"
          className="topbar__menu-btn"
          aria-expanded={open}
          aria-controls="site-menu"
          onClick={() => setOpen((value) => !value)}
        >
          Menu
        </button>
      </div>
      <div id="site-menu" className="topbar__menu" data-open={open ? 'true' : 'false'}>
        <nav className="nav" aria-label="Site">
          {NAV.map(([path, label]) => (
            <a key={path} href={siteUrl(path)} aria-current={label === active ? 'page' : undefined}>
              {label}
            </a>
          ))}
        </nav>
        {views && (
          <div className="views" role="group" aria-label="Which view to read">
            <button type="button" className="views__btn" aria-pressed={!showTech} onClick={() => setTech(false)}>
              Product
            </button>
            <button type="button" className="views__btn" aria-pressed={showTech} onClick={() => setTech(true)}>
              Tech
            </button>
          </div>
        )}
      </div>
    </header>
  );
}

/**
 * The one footer: the scope line, the links, and one quiet line on the data. `stale` is only set
 * once the data has loaded, so the data line stays out of a page that has nothing to report yet.
 */
export function Footer({
  asOf,
  stale,
  onRefresh,
}: {
  asOf?: string;
  stale?: boolean;
  onRefresh?: () => Promise<void>;
}) {
  const [busy, setBusy] = useState(false);
  const [refreshError, setRefreshError] = useState<string | null>(null);
  const limitReasonId = useId();
  const limitUntil = rateLimitResetAt();
  const dataLine = [
    asOf ? `Project data as of ${asOf}.` : '',
    stale ? 'Project data is a saved copy; GitHub could not be reached.' : '',
  ]
    .filter(Boolean)
    .join(' ');

  const handleRefresh = async () => {
    if (busy || limitUntil !== null) return;
    setBusy(true);
    setRefreshError(null);
    try {
      await (onRefresh ? onRefresh() : refreshSiteData());
    } catch {
      setRefreshError('Could not refresh from GitHub. Showing the last loaded data.');
    } finally {
      setBusy(false);
    }
  };

  const resetLabel =
    limitUntil !== null
      ? new Date(limitUntil).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })
      : '';

  return (
    <footer className="foot">
      <p>TrueBalance helps you keep records. It is not tax or legal advice.</p>
      <nav className="foot__links" aria-label="More">
        <a href={TRUST_PAGE}>Trust</a>
        <a href={siteUrl('features/')}>Feature map</a>
        <a href={siteUrl('board/')}>Board</a>
        <a href={siteUrl('roadmap/')}>Roadmap</a>
        <a href={REPO_PAGE}>Source on GitHub</a>
      </nav>
      {stale !== undefined && dataLine && (
        <div className="foot__live">
          <div className="foot__refresh">
            <p className="foot__data">{dataLine}</p>
            <button
              type="button"
              className="foot__btn"
              disabled={busy || limitUntil !== null}
              aria-busy={busy ? 'true' : undefined}
              aria-describedby={limitUntil !== null ? limitReasonId : undefined}
              onClick={handleRefresh}
            >
              {busy ? 'Refreshing...' : 'Refresh'}
            </button>
          </div>
          {limitUntil !== null && (
            <p id={limitReasonId} className="foot__status">
              {`GitHub's hourly limit for this network is used up. Try again after ${resetLabel}.`}
            </p>
          )}
          {refreshError && (
            <p className="foot__status foot__status--error" role="status">
              {refreshError}
            </p>
          )}
          <p className="foot__hint">GitHub can take up to 5 minutes to show a change.</p>
        </div>
      )}
    </footer>
  );
}
