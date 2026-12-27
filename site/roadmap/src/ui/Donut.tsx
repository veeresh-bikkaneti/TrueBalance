import { donutSlices, progress } from '../data/boardChart';
import type { Loaded } from '../data/loadSite';
import { prettyDate } from '../data/stops';
import { mission } from '../shell/useSiteData';
import './donut.css';

const RADIUS = 80;
const MILESTONES = [80, 90];
const TONES = ['var(--done)', 'var(--ink)', 'var(--soft)', 'var(--rule)'];

/** A point on the ring's circle, `share` percent of the way clockwise from the top. */
const at = (share: number, radius: number) => {
  const angle = (share / 100) * 2 * Math.PI;
  return { x: Math.sin(angle) * radius, y: -Math.cos(angle) * radius };
};

/** Overall product status for buyers: the whole board as one ring, with the numbers in words. */
export function Donut({ data }: { data: Loaded }) {
  const { whole } = progress(data.board);
  const slices = donutSlices(data.board);
  const passed = (mark: number) => whole.total > 0 && whole.done * 100 >= mark * whole.total;
  const date = mission.targetDate.trim();
  const release = date ? `Release: ${prettyDate(date)}` : 'Date to be set';
  const spoken = [
    `${whole.percent}% done`,
    ...slices.map((slice) => `${slice.label} ${slice.total}`),
    ...MILESTONES.map((mark) => `${mark}% milestone ${passed(mark) ? 'passed' : 'not passed'}`),
    release,
  ].join(', ');

  let start = 0;
  return (
    <section className="donut" aria-label="Product status">
      <svg viewBox="-190 -112 302 220" role="img" aria-label={spoken}>
        {slices.map((slice, index) => {
          const share = whole.total ? (slice.total / whole.total) * 100 : 0;
          const offset = start;
          start += share;
          return (
            <circle key={slice.label} r={RADIUS} fill="none" stroke={TONES[index]} strokeWidth="28" pathLength="100"
              strokeDasharray={`${share} ${100 - share}`} strokeDashoffset={-offset} transform="rotate(-90)" />
          );
        })}
        {MILESTONES.map((mark) => {
          const from = at(mark, RADIUS - 14);
          const to = at(mark, RADIUS + 20);
          const label = at(mark, RADIUS + 28);
          return (
            <g key={mark}>
              <line className="donut__tick" x1={from.x} y1={from.y} x2={to.x} y2={to.y} />
              <circle className={passed(mark) ? 'donut__mark donut__mark--passed' : 'donut__mark'} cx={to.x} cy={to.y} r="4" />
              <text className="donut__milestone" x={label.x} y={label.y} textAnchor="end">{mark}% milestone</text>
            </g>
          );
        })}
        <text className="donut__figure" textAnchor="middle" y="6">{whole.percent}%</text>
        <text className="donut__done" textAnchor="middle" y="28">done</text>
      </svg>
      <ul className="donut__key">
        {slices.map((slice, index) => (
          <li key={slice.label}>
            <span className="donut__swatch" style={{ background: TONES[index] }} aria-hidden="true" />
            {slice.label} <strong>{slice.total}</strong>
          </li>
        ))}
      </ul>
      <p className="donut__release">{release}</p>
    </section>
  );
}
