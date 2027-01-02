import { RING_WORDS, type RingStage, type WindowsRing } from '../data/platformStatus';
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

const RING_RADIUS = 80;
const RING_STROKE = 24;
/** The accent is --done. In progress is a lighter tint of it, so it reads apart from Delivered. */
const SLICE_STYLE: Record<RingStage, string> = {
  Delivered: 'var(--done)',
  PR: 'var(--soft)',
  QA: 'var(--ink)',
  'In progress': 'color-mix(in srgb, var(--done) 78%, var(--paper))',
  New: 'var(--rule)',
};

/** The Windows ring: Delivered, then each open stage clockwise from the top, and the bare track for New. */
export function WindowsDonut({ ring }: { ring: WindowsRing }) {
  const spoken = [
    `${ring.percent}% done`,
    `${ring.done} of ${ring.total} delivered`,
    ...ring.slices.map((slice) => `${RING_WORDS[slice.stage]} ${slice.count}`),
  ].join(', ');
  let start = 0;
  return (
    <figure className="wdonut">
      <svg viewBox="0 0 200 200" role="img" aria-label={spoken}>
        <g transform="rotate(-90 100 100)">
          <circle className="wdonut__track" cx="100" cy="100" r={RING_RADIUS} fill="none" strokeWidth={RING_STROKE} />
          {ring.slices.map((slice) => {
            const share = ring.total ? (slice.count / ring.total) * 100 : 0;
            const offset = start;
            start += share;
            if (slice.stage === 'New' || share === 0) return null;
            return (
              <circle key={slice.stage} className="wdonut__slice" cx="100" cy="100" r={RING_RADIUS} fill="none"
                strokeWidth={RING_STROKE} pathLength={100} strokeDasharray={`${share} ${100 - share}`}
                strokeDashoffset={-offset} style={{ stroke: SLICE_STYLE[slice.stage] }} />
            );
          })}
        </g>
        <text className="wdonut__figure" x="100" y="106" textAnchor="middle">{ring.percent}%</text>
        <text className="wdonut__done" x="100" y="130" textAnchor="middle">done</text>
      </svg>
      <ul className="wdonut__key">
        {ring.slices.map((slice) => (
          <li key={slice.stage}>
            <span className="wdonut__swatch" style={{ background: SLICE_STYLE[slice.stage] }} aria-hidden="true" />
            {RING_WORDS[slice.stage]} <strong>{slice.count}</strong>
          </li>
        ))}
      </ul>
      {ring.message && <p className="wdonut__message" role="status">{ring.message}</p>}
      <p className="wdonut__note">{ring.note}</p>
    </figure>
  );
}
