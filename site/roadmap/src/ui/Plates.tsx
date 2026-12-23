import type { Stop } from '../data/stops';

/** The ticket plates for a stop: filled means Done, outlined means open. Tech view only,
 *  collapsed under a "Tickets (n)" details in the InfoPanel (R8 Phase C). */
export function Plates({ stop }: { stop: Stop }) {
  const plates = stop.plates ?? [];
  if (!plates.length) return null;
  return (
    <ul className="plates">
      {plates.map((plate) => (
        <li key={plate.id} className={plate.done ? 'plate plate--done' : 'plate'}>
          <span className="plate__id">{plate.id}</span>
          <span className="plate__gap">{plate.gap || 'no gap line on the board'}</span>
        </li>
      ))}
    </ul>
  );
}
