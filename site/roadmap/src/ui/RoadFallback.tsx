import type { Stop } from '../data/stops';
import { Plates } from './Plates';

type Props = { stops: Stop[]; tech: boolean; onBack?: () => void };

/**
 * The same road, as a list you scroll: same stops, same words, no WebGL and no motion.
 * Used when the page has no WebGL or the reader asked for reduced motion, and when a reader picks
 * the list. `onBack` is passed only when WebGL exists, to return to the 3D road.
 */
export function RoadFallback({ stops, tech, onBack }: Props) {
  return (
    <section className="flat" aria-label="The roadmap as a road you scroll down">
      {onBack && (
        <button type="button" className="btn" onClick={onBack}>
          Back to the 3D road
        </button>
      )}
      <ol className="flat__road">
        {stops.map((stop) => (
          <li
            key={stop.id}
            id={`stop-${stop.id}`}
            tabIndex={-1}
            className={`flat__stop flat__stop--${stop.kind}`}
            data-stop={stop.id}
          >
            <p className="panel__eyebrow">{stop.eyebrow}</p>
            <h2 className="panel__title">{stop.title}</h2>
            {stop.releaseLine && <p className="panel__date">{stop.releaseLine}</p>}
            {stop.kind === 'destination' && stop.destination && (
              <>
                <p className="panel__visionline">{stop.body}</p>
                <p className="panel__date panel__date--big">{stop.destination.dateLine}</p>
                {stop.destination.forecast && <p className="panel__forecast">{stop.destination.forecast}</p>}
              </>
            )}
            {stop.kind !== 'destination' && <p className="panel__body">{stop.body}</p>}
            {stop.improving && stop.improving.length > 0 && (
              <p className="panel__improving">Still improving: {stop.improving.join(', ')}</p>
            )}
            {tech && <Plates stop={stop} />}
          </li>
        ))}
      </ol>
    </section>
  );
}
