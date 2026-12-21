import type { Stop } from '../data/stops';
import { Plates } from './Plates';

type Props = { stop: Stop; percent: number };

/** The words for the stop the walker is reading. Real DOM, so a screen reader gets all of it. */
export function InfoPanel({ stop, percent }: Props) {
  return (
    <aside className="panel" aria-live="polite">
      <p className="panel__eyebrow">{stop.eyebrow}</p>
      <h2 className="panel__title">{stop.title}</h2>
      <p className="panel__body">{stop.body}</p>
      <Plates stop={stop} />
      <p className="panel__rule">{percent}% of the board is Done.</p>
    </aside>
  );
}
