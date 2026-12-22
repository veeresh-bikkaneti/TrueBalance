import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';

/**
 * The view state: Product or Tech. One toggle on every page, remembered across pages and
 * visits in localStorage. Tech view is the only place a ticket ID, an FT- number, a count or
 * a PR link may render.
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
      // A blocked storage loses only the memory of the toggle.
    }
  };
  return <ViewContext.Provider value={{ tech, setTech }}>{children}</ViewContext.Provider>;
}

export const useView = () => useContext(ViewContext);

const NAV = [
  ['index.html', 'Home'],
  ['board.html', 'Board'],
  ['map.html', 'Feature map'],
  ['demos.html', 'Screens'],
  ['road.html', 'Roadmap'],
] as const;

/** The one header for every page: brand, the same nav, the same active state, the view toggle.
 *  A page with nothing to change between views hides the toggle rather than leaving it inert. */
export function Header({ active, hideToggle = false }: { active: string; hideToggle?: boolean }) {
  const { tech, setTech } = useView();
  useEffect(() => {
    document.documentElement.dataset.view = tech ? 'tech' : 'product';
  }, [tech]);
  return (
    <header className="topbar">
      <div className="topbar__brand">
        <a className="brand" href="index.html">
          <svg viewBox="0 0 26 26" aria-hidden="true">
            <rect x="2" y="3" width="22" height="20" rx="3" fill="none" stroke="currentColor" strokeWidth="2.4" />
            <path d="M2 10h22M2 16h22M10 3v20" stroke="currentColor" strokeWidth="2" />
          </svg>
          TrueBalance
        </a>
        <span className="brand__note">free, offline bookkeeping</span>
      </div>
      <nav className="nav" aria-label="Site">
        {NAV.map(([href, label]) => (
          <a key={href} href={href} aria-current={label === active ? 'page' : undefined}>
            {label}
          </a>
        ))}
      </nav>
      {!hideToggle && (
        <div className="views" role="group" aria-label="Which view to read">
          <button type="button" className="views__btn" aria-pressed={!tech} onClick={() => setTech(false)}>
            Product
          </button>
          <button type="button" className="views__btn" aria-pressed={tech} onClick={() => setTech(true)}>
            Tech
          </button>
        </div>
      )}
    </header>
  );
}

/** The one footer: where the data came from and when it was read. */
export function Footer({ asOf, stale }: { asOf?: string; stale?: boolean }) {
  return (
    <footer className="foot">
      <p>
        Live from GitHub, with a copy bundled at build time as the fallback
        {asOf ? (
          <>
            {' '}
            — as of <strong>{asOf}</strong>
            {stale ? ' (the bundled copy: GitHub was unreachable or limited)' : ''}
          </>
        ) : (
          ''
        )}
        . Counts, ticket IDs and PR links live in Tech view only. TrueBalance is recordkeeping
        support only, not tax or legal advice.
      </p>
    </footer>
  );
}
