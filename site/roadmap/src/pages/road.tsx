import { Suspense, lazy, useEffect, useMemo, useRef, useState } from 'react';
import { buildStops } from '../data/stops';
import { stopPositions } from '../scene/curve';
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

/** The roadmap page: the title, the stage the scene fills with its walk bar, the panel and the strip. */
export function RoadPage() {
  const { data, error } = useSiteData();
  const { tech } = useView();
  const { index } = useWalk();
  const webgl = useMemo(hasWebgl, []);
  const [flat, setFlat] = useState(() => calm() || !webgl);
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
  const count = stops.length;
  const active = count ? stops[Math.min(index, count - 1)] : null;

  // The page owns where each stop sits on the road, so the buttons and keys work with or without the scene.
  useEffect(() => {
    walk.setStops(stopPositions(count));
  }, [count]);

  /** In the list, a strip button scrolls to its stop and focuses it (no smooth scroll for reduced motion). */
  const focusStop = (i: number) => {
    const el = document.getElementById(`stop-${stops[i].id}`);
    el?.scrollIntoView?.({ block: 'start', behavior: calm() ? 'auto' : 'smooth' });
    el?.focus({ preventScroll: true });
  };

  return (
    <>
      <Header active="Roadmap" views />
      <main className="main">
        <section className="masthead">
          <h1 className="masthead__title">Where TrueBalance is going</h1>
        </section>

        {error && (
          <p className="oops">
            The board did not load ({error}). The road reads docs/backlog/backlog.md, live from
            GitHub with a bundled fallback.
          </p>
        )}

        {data && active && !flat && (
          <div className="roadwrap">
            <div className="roadcol">
              <div
                className="stage"
                ref={host}
                tabIndex={0}
                role="group"
                aria-label={`The road, stop ${index + 1} of ${count}. Arrow keys move between stops.`}
              >
                <Suspense fallback={<Poster />}>{fonts ? <Scene stops={stops} /> : <Poster />}</Suspense>
                {!fonts && <Poster />}
              </div>
              <div className="walkbar">
                <button
                  type="button"
                  aria-disabled={index === 0 ? 'true' : undefined}
                  onClick={() => walk.stepBy(-1)}
                >
                  Previous
                </button>
                <button
                  type="button"
                  aria-disabled={index === count - 1 ? 'true' : undefined}
                  onClick={() => walk.stepBy(1)}
                >
                  Next
                </button>
                <span className="count">
                  Stop {index + 1} of {count}
                </span>
                <button type="button" className="list" onClick={() => setFlat(true)}>
                  Read as a list
                </button>
              </div>
            </div>
            <InfoPanel stop={active} tech={tech} />
          </div>
        )}

        {data && active && flat && (
          <RoadFallback stops={stops} tech={tech} onBack={webgl ? () => setFlat(false) : undefined} />
        )}

        {data && <MapStrip stops={stops} active={index} onGo={(i) => (flat ? focusStop(i) : walk.jumpTo(i))} />}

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
