import { Suspense, lazy, useEffect, useRef, useState } from 'react';
import { overall } from './data/stops';
import { useRoad } from './data/useRoad';
import { bindWalk } from './state/controls';
import { useWalk } from './state/hooks';
import { walk } from './state/walk';
import { InfoPanel } from './ui/InfoPanel';
import { MapStrip } from './ui/MapStrip';
import { PointerTag } from './ui/PointerTag';
import { RoadFallback } from './ui/RoadFallback';

const Scene = lazy(() => import('./scene/Scene'));

const hasWebgl = () => {
  try {
    const canvas = document.createElement('canvas');
    return Boolean(canvas.getContext('webgl2') ?? canvas.getContext('webgl'));
  } catch {
    return false;
  }
};

const calm = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;

/** Page shell: masthead, the stage the scene fills, the panel and the strip. No scene logic here. */
export function App() {
  const { road, error } = useRoad();
  const { index } = useWalk();
  const [flat, setFlat] = useState(() => calm() || !hasWebgl());
  const [fonts, setFonts] = useState(false);
  const [tech, setTech] = useState(false);
  const host = useRef<HTMLDivElement>(null);

  useEffect(() => {
    document.fonts?.ready.then(() => setFonts(true));
  }, []);

  useEffect(() => {
    if (!road || flat || !host.current) return;
    return bindWalk(host.current);
  }, [road, flat]);

  const counts = road ? overall(road.board) : null;
  const active = road ? road.stops[Math.min(index, road.stops.length - 1)] : null;

  return (
    <div className="page">
      <header className="masthead">
        <div className="masthead__brand">
          <a className="brand" href="../">
            TrueBalance
          </a>
          <span className="brand__note">free, offline bookkeeping</span>
        </div>
        <h1 className="masthead__title">
          Walk the road from the values to the destination
        </h1>
        <p className="masthead__lede">
          Why TrueBalance exists, what works today, the milestones so far, what comes next, and the
          destination at the end: a tentative date, shown only when the owner sets it.
        </p>
        <div className="views" role="group" aria-label="Which view to read">
          <button
            type="button"
            className="views__btn"
            aria-pressed={!tech}
            onClick={() => setTech(false)}
          >
            Product view
          </button>
          <button
            type="button"
            className="views__btn"
            aria-pressed={tech}
            onClick={() => setTech(true)}
          >
            Tech view
          </button>
        </div>
        {tech && counts && (
          <div className="meter">
            <div className="meter__bar" role="img" aria-label={`${counts.percent}% of the board is done`}>
              <span style={{ width: `${counts.percent}%` }} />
            </div>
            <p className="meter__text">
              <strong>{counts.percent}%</strong> of the board is Done
              {road ? ` (${counts.done} of ${counts.total} rows)` : ''}
            </p>
          </div>
        )}
      </header>

      {error && (
        <p className="oops">
          The board did not load ({error}). The road reads docs/backlog/backlog.md next to this page.
        </p>
      )}

      <main className="main">
        {road && active && !flat && (
          <div className="stage" ref={host}>
            <Suspense fallback={<Poster />}>
              {fonts ? <Scene stops={road.stops} /> : <Poster />}
            </Suspense>
            {!fonts && <Poster />}
          </div>
        )}

        {road && active && flat && <RoadFallback stops={road.stops} tech={tech} />}

        {road && active && !flat && (
          <div className="below">
            <InfoPanel stop={active} tech={tech} />
            <div className="how">
              <h2>How to walk it</h2>
              <ul>
                <li>Move the pointer up the road, or scroll down, and the walker walks on.</li>
                <li>Move back to walk back. Let go and it stops at the nearest sign to read.</li>
                <li>Arrow keys, Page Up and Page Down jump a stop. Home and End go to the ends.</li>
                <li>
                  <button type="button" className="link" onClick={() => setFlat(true)}>
                    Read it as a plain list instead
                  </button>
                </li>
              </ul>
            </div>
          </div>
        )}

        {road && (
          <MapStrip stops={road.stops} active={index} onGo={(i) => walk.jumpTo(i)} />
        )}

        {!road && !error && (
          <p className="oops">Reading the board…</p>
        )}
      </main>

      <footer className="foot">
        <p>
          The road is read from{' '}
          <a href="https://github.com/veeresh-bikkaneti/TrueBalance/blob/main/docs/backlog/backlog.md">
            docs/backlog/backlog.md
          </a>{' '}
          and the releases data on this site. Mission, values, what works today, the wave goals, the
          vision and the target date live in <code>site/roadmap/src/content/mission.json</code>; the
          date stays "Date to be set" until the owner sets it. Counts, ticket IDs and PR links live
          in Tech view only. TrueBalance is recordkeeping support only, not tax or legal advice.
        </p>
      </footer>
      <PointerTag />
    </div>
  );
}

function Poster() {
  return (
    <div className="poster" aria-hidden="true">
      <div className="poster__road" />
      <p>Setting out on the road…</p>
    </div>
  );
}
