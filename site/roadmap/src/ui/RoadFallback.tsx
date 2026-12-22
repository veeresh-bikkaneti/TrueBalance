import type { Stop } from '../data/stops';
import { Plates } from './Plates';

type Props = { stops: Stop[]; tech: boolean };

/**
 * The same road, as a list you scroll: same stops, same words, no WebGL and no motion.
 * Used when the page has no WebGL or the reader asked for reduced motion. This is the calm
 * still version of the destination: the words are already there, nothing animates.
 */
export function RoadFallback({ stops, tech }: Props) {
  return (
    <section className="flat" aria-label="The roadmap as a road you scroll down">
      <ol className="flat__road">
        {stops.map((stop) => (
          <li key={stop.id} className={`flat__stop flat__stop--${stop.kind}`} data-stop={stop.id}>
            <p className="panel__eyebrow">{stop.eyebrow}</p>
            <h2 className="panel__title">{stop.title}</h2>
            {stop.date && <p className="panel__date">Released {stop.date}</p>}
            {stop.kind === 'destination' && stop.destination && (
              <>
                <p className="panel__visionline">{stop.body}</p>
                <p className="panel__date panel__date--big">{stop.destination.dateLine}</p>
                {stop.destination.forecast && <p className="panel__forecast">{stop.destination.forecast}</p>}
              </>
            )}
            {stop.kind !== 'destination' && <p className="panel__body">{stop.body}</p>}
            {stop.thumb && (
              <div className={`thumb thumb--${stop.thumb}`} aria-hidden="true">
                <span className="thumb__bar" />
                <span className="thumb__line" />
                <span className="thumb__line thumb__line--short" />
                <span className="thumb__pill" />
              </div>
            )}
            {tech && <Plates stop={stop} />}
          </li>
        ))}
      </ol>
    </section>
  );
}
