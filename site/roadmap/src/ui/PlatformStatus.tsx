import { STAGES, type Staging } from '../data/boardStages';
import type { Loaded } from '../data/loadSite';
import { platformStatus, plainName, type PlatformStatus as Status } from '../data/platformStatus';
import { prettyDate } from '../data/stops';
import { mission } from '../shell/useSiteData';
import './platformStatus.css';

const WORDS: Record<string, string> = {
  New: 'New',
  'In progress': 'In progress',
  PR: 'Peer review (PR)',
  QA: 'QA',
  Delivered: 'Delivered',
};
const tone = (stage: string) => `ps-stage ps-stage--${stage.replace(/ /g, '-')}`;

/**
 * Where each app stands, one card per platform. Every number comes from the launch rows on the
 * board (platformStatus), so the page and .agent/scripts/roadmap_counts.py agree by construction.
 */
export function PlatformStatus({ data, staging, tech }: { data: Loaded; staging: Staging; tech: boolean }) {
  const stageOf = new Map(staging.items.map((item) => [item.row.id, item.stage as string]));
  const date = mission.targetDate.trim();
  const release = date ? `Tentative: ${prettyDate(date)}` : 'Date to be set';
  return (
    <section className="plats" aria-label="Status by platform">
      <div className="plats__grid">
        {platformStatus(data.board).map((card) => (
          <PlatformCard key={card.platform} card={card} stageOf={stageOf} tech={tech} />
        ))}
      </div>
      <p className="plats__release">
        <strong>{release}</strong>
        <span>One release date for both apps.</span>
      </p>
    </section>
  );
}

function PlatformCard({ card, stageOf, tech }: { card: Status; stageOf: Map<string, string>; tech: boolean }) {
  const counts: Record<string, number> = Object.fromEntries(STAGES.map((stage) => [stage, 0]));
  counts.Delivered = card.done;
  for (const row of card.open) {
    // An open row that a merged pull request already names shows as Delivered on the board; here it
    // is still open, so it is counted with the New work until its row is ticked.
    const stage = stageOf.get(row.id) ?? 'New';
    counts[stage === 'Delivered' ? 'New' : stage] += 1;
  }
  const share = card.total ? (card.done / card.total) * 100 : 0;
  const spoken = `${card.platform} app: ${card.percent}% done, ${card.done} of ${card.total} delivered. `
    + STAGES.map((stage) => `${WORDS[stage]} ${counts[stage]}`).join(', ');

  return (
    <article className="plat" aria-label={`${card.platform} app`}>
      <div className="plat__top">
        <svg className="ring" viewBox="-60 -60 120 120" role="img" aria-label={spoken}>
          <circle className="ring__track" r="48" fill="none" strokeWidth="14" />
          {share > 0 && (
            <circle className="ring__fill" r="48" fill="none" strokeWidth="14" pathLength={100}
              strokeDasharray={`${share} 100`} transform="rotate(-90)" />
          )}
          <text className="ring__fig" textAnchor="middle" y="8">{card.percent}%</text>
          <text className="ring__sub" textAnchor="middle" y="26">done</text>
        </svg>
        <div>
          <h2>{card.platform} app</h2>
          <p className="plat__count">{card.done} of {card.total} delivered</p>
          <p className="plat__state">{card.open.length} left</p>
        </div>
      </div>
      <div className="stagebar" aria-hidden="true">
        {STAGES.filter((stage) => counts[stage]).map((stage) => (
          <span key={stage} className={tone(stage)} style={{ flexGrow: counts[stage] }} />
        ))}
      </div>
      <ul className="stagekey">
        {STAGES.map((stage) => (
          <li key={stage} className={`${tone(stage)}${counts[stage] ? '' : ' zero'}`}>
            {WORDS[stage]} <b>{counts[stage]}</b>
          </li>
        ))}
      </ul>
      <h3>What is left</h3>
      {card.open.length === 0 ? (
        <p className="plat__none">Nothing left in launch scope.</p>
      ) : (
        <ul className="left">
          {card.open.map((row) => {
            const stage = stageOf.get(row.id) ?? 'New';
            return (
              <li key={row.id}>
                <span className="what">{plainName(row)}</span>
                {tech && (
                  <>
                    <span className="id">{row.id}</span>
                    <span className={`chip ${tone(stage)}`}>{WORDS[stage] ?? stage}</span>
                  </>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </article>
  );
}
