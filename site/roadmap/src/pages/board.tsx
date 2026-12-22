import { useMemo, useState } from 'react';
import { boardChart, KIND_LABEL, type Bar } from '../data/boardChart';
import { rollUp } from '../data/features';
import type { Loaded } from '../data/loadSite';
import { prettyDate } from '../data/stops';
import { Footer, Header, useView } from '../shell/shell';
import { mission, useSiteData } from '../shell/useSiteData';

const STATUSES = ['Backlog', 'Ready', 'In progress', 'In review', 'Done'];
const SEVS = ['Must', 'Should', 'Could'] as const;
const KIND1: Record<string, string> = { FT: 'Feature', BG: 'Bug', TD: 'Debt' };
const prLink = (n: number) => `https://github.com/veeresh-bikkaneti/TrueBalance/pull/${n}`;

/** Board: Product view reads plain words; Tech view is the working board with every ID and link. */
export function BoardPage() {
  const { data, error } = useSiteData();
  return (
    <>
      <Header active="Board" />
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
  return tech ? <TechBoard data={data} /> : <ProductBoard data={data} />;
}

function ProductBoard({ data }: { data: Loaded }) {
  const features = rollUp(mission.worksToday, data.board);
  const releases = data.releases.slice().sort((a, b) => (a.date < b.date ? 1 : -1));
  const { delivery } = boardChart(data.board);
  const newest = releases[0];
  return (
    <>
      <section className="masthead">
        <h1 className="masthead__title">The board, in plain words</h1>
        <details className="about">
          <summary>About this page</summary>
          <p className="masthead__lede">
            What works today, what shipped in each release, and what comes next — every number
            computed from the board as it is on GitHub right now.
          </p>
        </details>
      </section>

      <section className="meter meter--wide" aria-label={`Delivery: ${delivery.percent}% of the planned rows are done`}>
        <div className="meter__bar" aria-hidden="true">
          <span style={{ width: `${delivery.percent}%` }} />
        </div>
        <p className="meter__text">
          <strong>{delivery.percent}% delivered</strong> — the share of the work not marked Later that
          is done. {delivery.later} marked Later, counted apart.
        </p>
      </section>

      <h2 className="sec">What works today</h2>
      <div className="feats-grid">
        {features.map((feature) => (
          <article key={feature.title} className="panel">
            <h3 className="feat__title">{feature.title}</h3>
            <p className="panel__body">{feature.benefit}</p>
            <p className="panel__date">{feature.complete ? 'Works today' : 'Almost done'}</p>
          </article>
        ))}
      </div>

      <h2 className="sec">What shipped in each release</h2>
      <div className="releases">
        {releases.map((release) => (
          <article key={release.version} className="panel">
            <p className="panel__eyebrow">Big milestone</p>
            <h3 className="feat__title">Version {release.version}</h3>
            {release.date && <p className="panel__date">{prettyDate(release.date)}</p>}
            <p className="panel__body">{mission.releaseHighlights[release.version] ?? 'The release notes list what it brought.'}</p>
          </article>
        ))}
      </div>

      <h2 className="sec">What's next</h2>
      <div className="releases">
        {nextWaves(data).map((wave) => (
          <article key={wave.wave} className="panel">
            <p className="panel__eyebrow">{wave.wave}</p>
            <h3 className="feat__title">{wave.goal}</h3>
            {wave.total > 0 && wave.done === wave.total && <p className="panel__date">Done</p>}
          </article>
        ))}
      </div>

      <p className="note">
        Newest release: {newest ? `Version ${newest.version}${newest.date ? `, ${prettyDate(newest.date)}` : ''}` : 'none yet'}.
        The ticket-level board is one toggle away, in Tech view.
      </p>
    </>
  );
}

function nextWaves(data: Loaded) {
  const waves: string[] = [];
  for (const chunk of data.board.chunks) {
    if (chunk.wave === 'Now' || chunk.wave === 'Every wave') continue;
    if (!waves.includes(chunk.wave)) waves.push(chunk.wave);
  }
  return waves.map((wave) => ({
    wave,
    goal: mission.waveGoals[wave] ?? wave,
    done: data.board.chunks.filter((chunk) => chunk.wave === wave).flatMap((chunk) => chunk.tickets).filter((id) => data.board.byId.get(id)?.done).length,
    total: data.board.chunks.filter((chunk) => chunk.wave === wave).flatMap((chunk) => chunk.tickets).length,
  }));
}

/* ---- Tech view: the working board. ---- */

type Filters = { kind: Set<string>; sev: Set<string>; seat: string; epic: string; q: string };

const EMPTY: Filters = { kind: new Set(), sev: new Set(), epic: '', seat: '', q: '' };

function TechBoard({ data }: { data: Loaded }) {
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
  const newest = data.releases.slice().sort((a, b) => (a.date < b.date ? 1 : -1))[0];
  const open = data.pulls.filter((pull) => pull.state === 'open');

  return (
    <>
      <section className="masthead">
        <h1 className="masthead__title">Features, bugs and tech debt</h1>
        <details className="about">
          <summary>About this page</summary>
          <p className="masthead__lede">
            Read from the board on main
            {data.boardSource.asOf ? ` as of ${data.boardSource.asOf}` : ''}. Newest release:{' '}
            {newest ? `Version ${newest.version}` : 'none yet'}. {open.length} open pull requests.
          </p>
        </details>
      </section>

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
      {tab === 'board' && <Columns rows={rows} />}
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

function Columns({ rows }: { rows: Loaded['board']['rows'] }) {
  return (
    <div className="board">
      {STATUSES.map((status) => {
        const inColumn = rows.filter((row) => (status === 'Done' ? row.done : !row.done && row.status === status));
        return (
          <section key={status} className="col" aria-label={`${status}: ${inColumn.length}`}>
            <h3>
              <span>{status}</span>
              <span>{inColumn.length}</span>
            </h3>
            {inColumn.map((row) => (
              <article key={row.id} className={`card${row.done ? ' done' : ''}`}>
                <span className="id">{row.id}</span>
                <span className="kind">{KIND1[row.kind]}</span>
                <p>{row.gap || row.feature}</p>
                <div className="meta">
                  <span>{row.feature}</span>
                  {row.prs.map((n) => (
                    <a key={n} href={prLink(n)}>
                      PR {n}
                    </a>
                  ))}
                </div>
              </article>
            ))}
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
  const newest = data.releases.slice().sort((a, b) => (a.date < b.date ? 1 : -1))[0];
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
