import { useEffect, useRef } from 'react';
import type { Stop } from '../data/stops';

type Props = { stops: Stop[]; active: number; onGo: (index: number) => void };

/**
 * The strip of stops under the road. Clicking one walks there, it does not cut. The current stop is
 * kept in view by scrolling the strip itself sideways; the page never scrolls for it.
 */
export function MapStrip({ stops, active, onGo }: Props) {
  const list = useRef<HTMLUListElement>(null);

  useEffect(() => {
    const ul = list.current;
    const button = ul?.querySelectorAll('button')[active] as HTMLElement | undefined;
    if (!ul || !button) return;
    const left = button.getBoundingClientRect().left - ul.getBoundingClientRect().left + ul.scrollLeft;
    ul.scrollLeft = Math.max(0, left - (ul.clientWidth - button.offsetWidth) / 2);
  }, [active, stops.length]);

  return (
    <nav aria-label="Stops on the road">
      <ul className="strip" ref={list}>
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
