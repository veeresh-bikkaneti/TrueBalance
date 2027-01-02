import { useMemo, useState } from 'react';
import { boardChart, KIND_LABEL, type Bar } from '../data/boardChart';
import { STAGES, stageRows, stageSentence, type StagedRow, type Staging } from '../data/boardStages';
import { rollUp } from '../data/features';
import type { Loaded } from '../data/loadSite';
import { prettyDate } from '../data/stops';
import { releaseKind, releaseLine, upcoming } from '../data/wording';
import { Footer, Header, useView } from '../shell/shell';
import { siteUrl } from '../shell/site';
import { mission, useSiteData } from '../shell/useSiteData';
import { Donut } from '../ui/Donut';
import { PlatformStatus } from '../ui/PlatformStatus';
import { Progress } from '../ui/Progress';
import { Destination, OpenWork, ReleaseMeter } from '../ui/ReleaseStory';

const SEVS = ['Must', 'Should', 'Could'] as const;
const KIND1: Record<string, string> = { FT: 'Feature', BG: 'Bug', TD: 'Debt' };
const prLink = (n: number) => `https://github.com/veeresh-bikkaneti/TrueBalance/pull/${n}`;

/** Board: Product view reads plain words; Tech view is the working board with every ID and link. */
export function BoardPage() {
  const { data, error } = useSiteData();
  return (
    <>
      <Header active="Board" views />
      <main className="main">
        {!data && !error && <p className="oops">Reading the board…</p>}
        {error && <p className="oops">The data did not load ({error}).</p>}
        {data && <BoardBody data={data} />}
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
    </>
  );
}

function BoardBody({ data }: { data: Loaded }) {
  const { tech } = useView();
  // A stale copy of the pull list (for example after a 403) is not live: show the backlog's own status.
  const staging = useMemo(
    () => stageRows(data.board.rows, data.pullSource !== null && !data.pullSource.stale ? data.pulls : null),
    [data],
  );
  // The heading and the cards sit above the view switch, so the bars fill once and not per view.
  return (
    <>
      <section className="masthead">
        <h1 className="masthead__title">{tech ? 'Features, bugs and tech debt' : 'How the project is going'}</h1>
      </section>
      <PlatformStatus data={data} staging={staging} tech={tech} />
      {tech ? (
        <>
          <Progress data={data} />
          {!staging.live && <p className="board-fallback">Live stages unavailable, showing main</p>}
          <TechBoard data={data} staging={staging} />
        </>
      ) : (
        <>
          {!staging.live && <p className="board-fallback">Live stages unavailable, showing main</p>}
          <ProductBoard data={data} staging={staging} />
        </>
      )}
    </>
  );
}

// Two releases can share a day, so the higher version number breaks the tie.
const byNewest = (a: { date: string; version: string }, b: { date: string; version: string }) =>
  a.date !== b.date ? (a.date < b.date ? 1 : -1) : b.version.localeCompare(a.version, undefined, { numeric: true });

function ProductBoard({ data, staging }: { data: Loaded; staging: Staging }) {
  const features = rollUp(mission.worksToday, data.board, mission.stillImproving);
  const works = features.filter((feature) => feature.status === 'Works today').map((feature) => feature.title);
  const releases = data.releases.slice().sort(byNewest);
  return (
    <>
      <div className="release-row">
        <ReleaseMeter data={data} />
        <Donut data={data} />
      </div>

      <p className="board-stage-counts">{stageSentence(staging.items)}</p>

      <h2 className="sec">Works today</h2>
      {works.length ? (
        <ul className="bento">
          {works.map((title) => (
            <li key={title} className="bento__card">
              {title}
            </li>
          ))}
        </ul>
      ) : (
        <p className="sub">Nothing is ready for use yet.</p>
      )}
      <p>
        <a href={siteUrl('features/')}>See the feature map</a>
      </p>

      <h2 className="sec">Milestones reached</h2>
      <div className="releases">
        {releases.map((release) => (
          <article key={release.version} className="panel">
            <p className="panel__eyebrow">{releaseKind(release.version)}</p>
            <h3 className="feat__title">Version {release.version}</h3>
            <p className="panel__date">{releaseLine(release)}</p>
            <p className="panel__body">{mission.releaseHighlights[release.version] ?? 'The release notes list what it brought.'}</p>
          </article>
        ))}
      </div>

      <h2 className="sec">What's next</h2>
      {upcoming(data.board, mission).length ? (
        <div className="releases">
          {upcoming(data.board, mission).map((wave) => (
            <article key={wave.wave} className="panel panel--coming">
              <h3 className="feat__title">{wave.goal}</h3>
              {wave.detail && <p className="panel__body">{wave.detail}</p>}
            </article>
          ))}
        </div>
      ) : (
        <p className="sub">Nothing is planned yet.</p>
      )}

      <Destination />
      <OpenWork data={data} />
    </>
  );
}

/* ---- Tech view: the working board. ---- */

type Filters = { kind: Set<string>; sev: Set<string>; seat: string; epic: string; q: string };

const EMPTY: Filters = { kind: new Set(), sev: new Set(), epic: '', seat: '', q: '' };

function TechBoard({ data, staging }: { data: Loaded; staging: Staging }) {
  const [filters, setFilters] = useState<Filters>(EMPTY);
  const [tab, setTab] = useState<'board' | 'backlog' | 'pulls'>('board');
  const rows = useMemo(() => {
    const q = filters.q.toLowerCase();
    return data.board.rows.filter(
      (row) =>
        (!filters.kind.size || filters.kind.has(row.kind)) &&
        (!filters.sev.size || (row.kind === 'FT' ? filters.kind.has('FT') : filters.sev.has(row.severity))) &&
        (!filters.seat || row.seat.includes(filters.seat)) &&
        (!filters.epic || row.epic === filters.epic) &&
        (!q || `${row.id} ${row.gap} ${row.feature} ${row.evidence}`.toLowerCase().includes(q)),
    );
  }, [data, filters]);
  const newest = data.releases.slice().sort(byNewest)[0];
  const open = data.pulls.filter((pull) => pull.state === 'open');
  const doneRows = data.board.rows.filter((row) => row.done).length;
  const openRows = data.board.rows.length - doneRows;
  const asOf = data.boardSource.asOf || data.pullSource?.asOf || '';

  return (
    <>
      <div className="facts">
        <div className="fact">
          <h2 className="fact__title">Latest release</h2>
          <p>
            {newest ? `Version ${newest.version}${newest.date ? `, ${prettyDate(newest.date)}` : ''}` : 'The first release is on its way.'}{' '}
            {newest ? mission.releaseHighlights[newest.version] ?? '' : ''}
          </p>
        </div>
        <div className="fact">
          <h2 className="fact__title">Open pull requests</h2>
          {open.length ? (
            <ul>
              {open.map((pull) => (
                <li key={pull.number}>
                  <a href={pull.url}>PR {pull.number}</a> {pull.title}
                </li>
              ))}
            </ul>
          ) : (
            <p>No open pull requests.</p>
          )}
        </div>
        <div className="fact">
          <h2 className="fact__title">Board counts</h2>
          <p>
            {doneRows} done · {openRows} open rows on the board{asOf ? `, as of ${asOf}` : ''}.
          </p>
        </div>
      </div>

      <nav className="tabs" aria-label="Views">
        {(['board', 'backlog', 'pulls'] as const).map((value) => (
          <button key={value} type="button" className="tabs__tab" aria-pressed={tab === value} onClick={() => setTab(value)}>
            {value === 'board' ? 'Board' : value === 'backlog' ? 'Backlog' : 'Pull requests'}
          </button>
        ))}
      </nav>

      {tab !== 'pulls' && (
        <div className="filters" role="group" aria-label="Filters">
          <span className="chips">
            {Object.keys(KIND_LABEL).map((kind) => (
              <button
                key={kind}
                type="button"
                className="chip"
                aria-pressed={filters.kind.has(kind)}
                onClick={() => setFilters({ ...filters, kind: toggleSet(filters.kind, kind) })}
              >
                {KIND_LABEL[kind]}
              </button>
            ))}
          </span>
          <span className="chips">
            {SEVS.map((sev) => (
              <button
                key={sev}
                type="button"
                className="chip"
                aria-pressed={filters.sev.has(sev)}
                onClick={() => setFilters({ ...filters, sev: toggleSet(filters.sev, sev) })}
              >
                {sev}
              </button>
            ))}
          </span>
          <select aria-label="Epic" value={filters.epic} onChange={(event) => setFilters({ ...filters, epic: event.target.value })}>
            <option value="">All epics</option>
            {data.board.epics.map((epic) => (
              <option key={epic.name}>{epic.name}</option>
            ))}
          </select>
          <input type="search" placeholder="Search items" aria-label="Search items" value={filters.q} onChange={(event) => setFilters({ ...filters, q: event.target.value })} />
          <span className="shown" aria-live="polite">
            Showing {rows.length} of {data.board.rows.length}
          </span>
        </div>
      )}

      {tab === 'board' && <BoardChart data={data} />}
      {tab === 'board' && <Columns items={staging.items.filter((item) => rows.includes(item.row))} />}
      {tab === 'backlog' && <Backlog rows={rows} pulls={data.pulls} />}
      {tab === 'pulls' && <Pulls data={data} />}
    </>
  );
}

/** The chart, counted from the same rows the columns below show. */
function BoardChart({ data }: { data: Loaded }) {
  const chart = boardChart(data.board);
  return (
    <section className="chart" aria-label="Done and open on the board">
      <h2 className="sec">Done and open, by kind</h2>
      {chart.kinds.map((item) => (
        <BarRow key={item.label} item={item} />
      ))}
      <p className="chart__note">
        Open bugs by severity:{' '}
        {chart.openBugs.map((bug) => `${bug.severity} ${bug.open}`).join(' · ')}.
      </p>
      <h2 className="sec">Done and open, by wave</h2>
      {chart.waves.map((item) => (
        <BarRow key={item.label} item={item} />
      ))}
    </section>
  );
}

/** One stacked bar with its numbers written beside it: colour never carries the meaning alone. */
function BarRow({ item }: { item: Bar }) {
  return (
    <div className="bar">
      <span className="bar__label">{item.label}</span>
      <span className="bar__track" aria-hidden="true">
        <span className="bar__done" style={{ width: `${item.percent}%` }} />
        <span className="bar__open" style={{ width: `${100 - item.percent}%` }} />
      </span>
      <span className="bar__text">
        {item.done} of {item.total} done, {item.percent}%
      </span>
    </div>
  );
}

function toggleSet(set: Set<string>, value: string): Set<string> {
  const next = new Set(set);
  if (next.has(value)) next.delete(value);
  else next.add(value);
  return next;
}

/** The PR a Delivered card links, or 0: the newest Delivered card is the one closed by the highest PR. */
const newestPr = (item: StagedRow) => item.pr ?? 0;
const DONE_SHOWN = 10;

function Columns({ items }: { items: StagedRow[] }) {
  const [showAll, setShowAll] = useState(false);
  const delivered = items.filter((item) => item.stage === 'Delivered').sort((a, b) => newestPr(b) - newestPr(a));
  return (
    <div className="board" role="region" aria-label="Board columns" tabIndex={0}>
      {STAGES.map((stage) => {
        const inColumn = stage === 'Delivered' ? delivered : items.filter((item) => item.stage === stage);
        const shown = stage === 'Delivered' && !showAll ? inColumn.slice(0, DONE_SHOWN) : inColumn;
        return (
          <section key={stage} className="col" aria-label={`${stage}: ${inColumn.length}`}>
            <h3>
              <span>{stage}</span>
              <span>{inColumn.length}</span>
            </h3>
            {shown.map(({ row, pr }) => (
              <article key={row.id} className={`card${row.done ? ' done' : ''}`}>
                <span className="id">{row.id}</span>
                <span className="kind">{KIND1[row.kind]}</span>
                <span className="card-stage">{stage}</span>
                <p>{row.gap || row.feature}</p>
                <div className="meta">
                  <span>{row.feature}</span>
                  {pr !== null && <a href={prLink(pr)}>PR {pr}</a>}
                </div>
              </article>
            ))}
            {stage === 'Delivered' && !showAll && inColumn.length > DONE_SHOWN && (
              <button type="button" className="show-all" onClick={() => setShowAll(true)}>
                Show all {inColumn.length}
              </button>
            )}
            {!inColumn.length && <div className="empty">Nothing here.</div>}
          </section>
        );
      })}
    </div>
  );
}

function Backlog({ rows, pulls }: { rows: Loaded['board']['rows']; pulls: Loaded['pulls'] }) {
  const mergeOf = (n: number) => pulls.find((pull) => pull.number === n && pull.merged)?.mergeCommitSha;
  return (
    <div className="list">
      <table className="stackt">
        <thead>
          <tr>
            <th />
            <th>ID</th>
            <th>Kind</th>
            <th>Severity</th>
            <th>Item</th>
            <th>Feature</th>
            <th>Status</th>
            <th>Closed by</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.id} className={row.done ? 'done' : ''}>
              <td data-l="Done">{row.done ? '✓' : ''}</td>
              <td className="n" data-l="ID">
                {row.id}
              </td>
              <td data-l="Kind">{KIND1[row.kind]}</td>
              <td data-l="Severity">{row.kind === 'FT' ? (row.done ? 'Shipped' : 'In flight') : row.severity}</td>
              <td data-l="Item">{row.gap}</td>
              <td data-l="Feature">{row.feature}</td>
              <td data-l="Status">{row.done ? 'Done' : row.status}</td>
              <td data-l="Closed by">
                {row.prs.length ? (
                  row.prs.map((n) => (
                    <span key={n} className="prref">
                      <a href={prLink(n)}>PR {n}</a>
                      {mergeOf(n) ? <small> · {mergeOf(n)!.slice(0, 7)}</small> : null}
                    </span>
                  ))
                ) : (
                  <small>{row.done ? 'no PR named' : '—'}</small>
                )}
              </td>
            </tr>
          ))}
          {!rows.length && (
            <tr>
              <td colSpan={8}>No items match.</td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  );
}

function Pulls({ data }: { data: Loaded }) {
  const open = data.pulls.filter((pull) => pull.state === 'open');
  const merged = data.pulls.filter((pull) => pull.merged);
  const newest = data.releases.slice().sort(byNewest)[0];
  return (
    <>
      <p className="note">
        {open.length} open and {merged.length} recently merged pull requests, read from the pulls
        endpoint. Newest release: {newest ? `Version ${newest.version}${newest.date ? `, ${prettyDate(newest.date)}` : ''}` : 'none yet'}.
      </p>
      <div className="list">
        <table className="stackt">
          <thead>
            <tr>
              <th>PR</th>
              <th>Title</th>
              <th>State</th>
              <th>Merge commit</th>
            </tr>
          </thead>
          <tbody>
            {open.map((pull) => (
              <tr key={pull.number}>
                <td className="n">
                  <a href={pull.url}>#{pull.number}</a>
                </td>
                <td>{pull.title}</td>
                <td>open</td>
                <td>—</td>
              </tr>
            ))}
            {merged.map((pull) => (
              <tr key={pull.number}>
                <td className="n">
                  <a href={pull.url}>#{pull.number}</a>
                </td>
                <td>{pull.title}</td>
                <td>merged</td>
                <td className="n">{pull.mergeCommitSha?.slice(0, 7) ?? '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
