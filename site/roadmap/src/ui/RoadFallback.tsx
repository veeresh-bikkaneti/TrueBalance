import type { Stop } from '../data/stops';
import { Plates } from './Plates';

type Props = { stops: Stop[]; percent: number };

/**
 * The same road, as a list you scroll: same stops, same words, same plates, no WebGL and no motion.
 * Used when the page has no WebGL or the reader asked for reduced motion.
 */
export function RoadFallback({ stops, percent }: Props) {
  return (
    <section className="flat" aria-label="The roadmap as a road you scroll down">
      <p className="flat__lede">
        {percent}% of the board is Done. Every stop below, in order, read from the board itself.
      </p>
      <ol className="flat__road">
        {stops.map((stop) => (
          <li key={stop.id} className={`flat__stop flat__stop--${stop.kind}`} data-stop={stop.id}>
            <p className="panel__eyebrow">{stop.eyebrow}</p>
            <h2 className="panel__title">{stop.title}</h2>
            <p className="panel__body">{stop.body}</p>
            <Plates stop={stop} />
          </li>
        ))}
      </ol>
    </section>
  );
}
