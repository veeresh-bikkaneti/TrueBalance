import { Suspense, lazy, useEffect, useRef, useState } from 'react';
import { buildStops } from '../data/stops';
import { bindWalk } from '../state/controls';
import { useWalk } from '../state/hooks';
import { walk } from '../state/walk';
import { Footer, Header, useView } from '../shell/shell';
import { mission, useSiteData } from '../shell/useSiteData';
import { InfoPanel } from '../ui/InfoPanel';
import { MapStrip } from '../ui/MapStrip';
import { PointerTag } from '../ui/PointerTag';
import { RoadFallback } from '../ui/RoadFallback';

const Scene = lazy(() => import('../scene/Scene'));

const hasWebgl = () => {
  try {
    const canvas = document.createElement('canvas');
    return Boolean(canvas.getContext('webgl2') ?? canvas.getContext('webgl'));
  } catch {
    return false;
  }
};

const calm = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;

/** The roadmap page: the shared header, the stage the scene fills, the panel and the strip. */
export function RoadPage() {
  const { data, error } = useSiteData();
  const { tech } = useView();
  const { index } = useWalk();
  const [flat, setFlat] = useState(() => calm() || !hasWebgl());
  const [fonts, setFonts] = useState(false);
  const host = useRef<HTMLDivElement>(null);

  useEffect(() => {
    document.fonts?.ready.then(() => setFonts(true));
  }, []);

  useEffect(() => {
    if (!data || flat || !host.current) return;
    return bindWalk(host.current);
  }, [data, flat]);

  const stops = data ? buildStops(data.board, mission, data.releases, new Date()) : [];
  const active = stops.length ? stops[Math.min(index, stops.length - 1)] : null;

  return (
    <>
      <Header active="Roadmap" />
      <main className="main">
        <section className="masthead">
          <h1 className="masthead__title">Walk the road from the values to the destination</h1>
          <details className="about">
            <summary>About this page</summary>
            <p className="masthead__lede">
              Why TrueBalance exists, what works today, the milestones so far, what comes next, and
              the destination at the end: a tentative date, shown only when the owner sets it.
            </p>
          </details>
        </section>

        {error && (
          <p className="oops">
            The board did not load ({error}). The road reads docs/backlog/backlog.md, live from
            GitHub with a bundled fallback.
          </p>
        )}

        {data && active && !flat && (
          <div className="roadwrap">
            <div className="stage" ref={host}>
              <Suspense fallback={<Poster />}>{fonts ? <Scene stops={stops} /> : <Poster />}</Suspense>
              {!fonts && <Poster />}
            </div>
            <InfoPanel stop={active} tech={tech} />
          </div>
        )}

        {data && active && flat && <RoadFallback stops={stops} tech={tech} />}

        {data && active && !flat && (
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
        )}

        {data && <MapStrip stops={stops} active={index} onGo={(i) => walk.jumpTo(i)} />}

        {!data && !error && <p className="oops">Reading the board…</p>}
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
      <PointerTag />
    </>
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
