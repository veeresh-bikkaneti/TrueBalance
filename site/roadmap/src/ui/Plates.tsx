import type { Stop } from '../data/stops';

/** The ticket plates for a stop: filled means Done, outlined means open. */
export function Plates({ stop }: { stop: Stop }) {
  if (!stop.plates.length) return null;
  return (
    <>
      <p className="panel__count">
        <strong>
          {stop.done} / {stop.total}
        </strong>{' '}
        tickets done
      </p>
      <ul className="plates">
        {stop.plates.map((plate) => (
          <li key={plate.id} className={plate.done ? 'plate plate--done' : 'plate'}>
            <span className="plate__id">{plate.id}</span>
            <span className="plate__gap">{plate.gap || 'no gap line on the board'}</span>
          </li>
        ))}
      </ul>
    </>
  );
}
