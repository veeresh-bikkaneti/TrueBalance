import type { Stop } from '../data/stops';

type Props = { stops: Stop[]; active: number; onGo: (index: number) => void };

/** The strip of stops under the road. Clicking one walks there, it does not cut. */
export function MapStrip({ stops, active, onGo }: Props) {
  return (
    <nav className="strip" aria-label="Stops on the road">
      <ul>
        {stops.map((stop, i) => (
          <li key={stop.id}>
            <button
              type="button"
              onClick={() => onGo(i)}
              aria-current={i === active ? 'true' : undefined}
              className={`strip__stop strip__stop--${stop.kind}`}
            >
              <span className="strip__dot" aria-hidden="true" />
              {stop.title}
            </button>
          </li>
        ))}
      </ul>
    </nav>
  );
}
