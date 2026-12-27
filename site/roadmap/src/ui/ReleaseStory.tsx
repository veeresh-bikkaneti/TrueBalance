import { openGroups, progress } from '../data/boardChart';
import type { Loaded } from '../data/loadSite';
import { prettyDate } from '../data/stops';
import { deliverySentence } from '../data/wording';
import { mission } from '../shell/useSiteData';
import './progress.css';

/** The one big number a buyer came for, counted from the board that was just read. */
export function ReleaseMeter({ data }: { data: Loaded }) {
  const { launch } = progress(data.board);
  return (
    <section className="hero-meter" aria-label="Progress to release">
      <p className="hero-meter__figure">{launch.percent}%</p>
      <h2>of the way to release</h2>
      <div className="life" aria-hidden="true">
        <span style={{ width: `${launch.percent}%` }} />
      </div>
      <p>{deliverySentence(data.board)}</p>
    </section>
  );
}

export function Destination() {
  const date = mission.targetDate.trim();
  return (
    <section className="destination" aria-label="Release destination">
      <h2>{mission.targetLabel}</h2>
      <p>{date ? `Tentative: ${prettyDate(date)}` : 'Date to be set'}</p>
    </section>
  );
}

/** Below the fold: how the remaining work splits, with each number written beside its bar. */
export function OpenWork({ data }: { data: Loaded }) {
  const groups = openGroups(data.board);
  const tallest = Math.max(1, ...groups.map((group) => group.total));
  return (
    <section aria-label="Open work">
      <h2 className="sec">What is still open</h2>
      <ul className="open-work">
        {groups.map((group) => (
          <li key={group.label}>
            <span>{group.label}</span>
            <span className="open-work__bar" aria-hidden="true" style={{ width: `${(group.total / tallest) * 100}%` }} />
            <strong>{group.total}</strong>
          </li>
        ))}
      </ul>
    </section>
  );
}
