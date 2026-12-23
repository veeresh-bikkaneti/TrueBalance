import type { Stop } from '../data/stops';
import { walk } from '../state/walk';
import { Plates } from './Plates';

type Props = { stop: Stop; tech: boolean };

/** A line that appears word by word: the destination's reveal. Calm under reduced motion (CSS). */
function Reveal({ text, className }: { text: string; className: string }) {
  return (
    <p className={className}>
      {text.split(' ').map((word, i) => (
        <span key={i} className="reveal__word" style={{ animationDelay: `${i * 90}ms` }}>
          {word}
        </span>
      ))}
    </p>
  );
}

/** The tiny screen thumbnail on a what-works-today card. Drawn in CSS, so it needs no download. */
export function Thumb({ kind }: { kind: string }) {
  return (
    <div className={`thumb thumb--${kind}`} aria-hidden="true">
      <span className="thumb__bar" />
      <span className="thumb__line" />
      <span className="thumb__line thumb__line--short" />
      <span className="thumb__pill" />
    </div>
  );
}

/**
 * The words for the stop the walker is reading. Real DOM, so a screen reader gets all of it.
 * Product view: plain words only. Tech view adds the ticket plates and the counts.
 */
export function InfoPanel({ stop, tech }: Props) {
  return (
    <aside className={`panel${stop.kind === 'destination' ? ' panel--destination' : ''}`} aria-live="polite">
      <p className="panel__eyebrow">{stop.eyebrow}</p>
      <h2 className="panel__title">{stop.title}</h2>
      {stop.date && <p className="panel__date">Released {stop.date}</p>}
      {stop.kind === 'destination' && stop.destination && (
        <>
          <Reveal text={stop.body} className="panel__visionline" />
          <Reveal text={stop.destination.dateLine} className="panel__date panel__date--big" />
          {stop.destination.forecast && <p className="panel__forecast">{stop.destination.forecast}</p>}
          <button type="button" className="btn panel__replay" onClick={() => walk.celebrate()}>
            Replay the celebration
          </button>
        </>
      )}
      {stop.kind !== 'destination' && <p className="panel__body">{stop.body}</p>}
      {stop.thumb && <Thumb kind={stop.thumb} />}
      {tech && stop.plates && stop.plates.length > 0 && (
        <details className="panel__tickets">
          <summary>Tickets ({stop.total ?? stop.plates.length})</summary>
          <Plates stop={stop} />
        </details>
      )}
    </aside>
  );
}
