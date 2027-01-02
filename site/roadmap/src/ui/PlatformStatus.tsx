import type { Staging } from '../data/boardStages';
import type { Loaded } from '../data/loadSite';
import { platformStatus, plainName, windowsRing } from '../data/platformStatus';
import { prettyDate } from '../data/stops';
import { mission } from '../shell/useSiteData';
import { WindowsDonut } from './Donut';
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
 * Where the Windows app stands: one donut of its launch rows by live stage, then what is left.
 * Android gets no ring here; its rows stay on the board. Every number comes from platformStatus and
 * the staged board, so the page and .agent/scripts/roadmap_counts.py agree by construction.
 */
export function PlatformStatus({ data, staging, tech }: { data: Loaded; staging: Staging; tech: boolean }) {
  const stageOf = new Map(staging.items.map((item) => [item.row.id, item.stage as string]));
  const date = mission.targetDate.trim();
  const release = date ? `Tentative: ${prettyDate(date)}` : 'Date to be set';
  const ring = windowsRing(data.board, staging);
  const open = platformStatus(data.board).find((status) => status.platform === 'Windows')?.open ?? [];
  return (
    <section className="plats" aria-label="Status by platform">
      <article className="plat" aria-label="Windows app">
        <h2>Windows app</h2>
        <p className="plat__count">{ring.done} of {ring.total} delivered</p>
        <p className="plat__state">{open.length} left</p>
        <WindowsDonut ring={ring} />
        <h3>What is left</h3>
        {open.length === 0 ? (
          <p className="plat__none">Nothing left in launch scope.</p>
        ) : (
          <ul className="left">
            {open.map((row) => {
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
      <p className="plats__release">
        <strong>{release}</strong>
        <span>One release date for both apps.</span>
      </p>
    </section>
  );
}
