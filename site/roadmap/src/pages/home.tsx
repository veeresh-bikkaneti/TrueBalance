import { destinationOf, prettyDate } from '../data/stops';
import { rollUp } from '../data/features';
import { Footer, Header, useView } from '../shell/shell';
import { mission, useSiteData } from '../shell/useSiteData';
import { Thumb } from '../ui/InfoPanel';

/** Home: what TrueBalance is, what works today, the destination ahead. Plain words only. */
export function HomePage() {
  const { data, error } = useSiteData();
  return (
    <>
      <Header active="Home" />
      <main className="main">
        {!data && !error && <p className="oops">Reading the board…</p>}
        {error && (
          <p className="oops">
            The data did not load ({error}). Every page reads docs/backlog/backlog.md and the
            releases, live from GitHub with a bundled fallback.
          </p>
        )}
        {data && <HomeBody data={data} />}
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
    </>
  );
}

/** The toggle must change what the page says: Product reads the journey, Tech reads the build. */
function HomeBody({ data }: { data: NonNullable<ReturnType<typeof useSiteData>['data']> }) {
  const { tech } = useView();
  return tech ? <TechHome data={data} /> : <ProductHome data={data} />;
}

function ProductHome({ data }: { data: NonNullable<ReturnType<typeof useSiteData>['data']> }) {
  const features = rollUp(mission.worksToday, data.board);
  const destination = destinationOf(mission, data.board, data.releases, new Date());
  return (
    <>
      <section className="hero">
        <div>
          <p className="panel__eyebrow">{mission.mission.eyebrow}</p>
          <h1 className="hero__title">{mission.mission.title}</h1>
          <div className="cta">
            <a className="btn primary" href="demos.html">
              See the screens
            </a>
            <a className="btn" href="board.html">
              Open the board
            </a>
            <a className="btn" href="road.html">
              Walk the roadmap
            </a>
          </div>
          <details className="about">
            <summary>About this page</summary>
            <p className="lede">{mission.mission.body}</p>
          </details>
        </div>
        <section className="track" aria-label="Where the project stands">
          <h2>Where it stands</h2>
          {features.slice(0, 4).map((feature) => (
            <div key={feature.title} className={`stop${feature.complete ? ' ok' : ''}`}>
              <span className="dot">{feature.complete ? '✓' : '·'}</span>
              <div>
                <b>{feature.title}</b>
                <small>{feature.benefit}</small>
              </div>
              <span className="pct">{feature.complete ? 'works today' : 'almost'}</span>
            </div>
          ))}
          <div className="stop">
            <span className="dot">·</span>
            <div>
              <b>{destination.label}</b>
              <small>{destination.dateLine}</small>
            </div>
            <span className="pct">{destination.forecast ? 'ahead' : ''}</span>
          </div>
        </section>
      </section>

      <h2 className="sec">What works today</h2>
      <div className="feats-grid">
        {features.map((feature) => (
          <article key={feature.title} className="panel">
            <h3 className="feat__title">{feature.title}</h3>
            <p className="panel__body">{feature.benefit}</p>
            <Thumb kind={feature.thumb} />
          </article>
        ))}
      </div>

      <div className="promises">
        <div className="promise">
          <h3>Offline by default</h3>
          <p>
            No telemetry, no cloud in the app's own code. The Windows web component may send
            Microsoft its own diagnostic data; the trust page says what is measured.
          </p>
        </div>
        <div className="promise">
          <h3>Built for your CPA</h3>
          <p>
            Real double-entry books and a yearly packet export. The goal ahead:{' '}
            {destination.dateLine}. Recordkeeping help, not tax advice.
          </p>
        </div>
      </div>
    </>
  );
}

/** Tech view: the latest release, the open pull requests, the counts and the as-of stamp. */
function TechHome({ data }: { data: NonNullable<ReturnType<typeof useSiteData>['data']> }) {
  const newest = data.releases.slice().sort((a, b) => (a.date < b.date ? 1 : -1))[0];
  const openPulls = data.pulls.filter((pull) => pull.state === 'open');
  const done = data.board.rows.filter((row) => row.done).length;
  const open = data.board.rows.length - done;
  const asOf = data.boardSource.asOf || data.pullSource?.asOf || '';
  return (
    <>
      <section className="hero">
        <div>
          <p className="panel__eyebrow">{mission.mission.eyebrow}</p>
          <h1 className="hero__title">{mission.mission.title}</h1>
          <details className="about">
            <summary>About this page</summary>
            <p className="lede">{mission.mission.body}</p>
          </details>
        </div>
      </section>

      <h2 className="sec">The build right now</h2>
      <div className="promises">
        <div className="promise">
          <h3>Latest release</h3>
          <p>
            {newest ? `Version ${newest.version}${newest.date ? `, ${prettyDate(newest.date)}` : ''}` : 'The first release is on its way.'}{' '}
            {newest ? mission.releaseHighlights[newest.version] ?? '' : ''}{' '}
            <a href="board.html">What shipped in each release</a>.
          </p>
        </div>
        <div className="promise">
          <h3>Open pull requests</h3>
          {openPulls.length ? (
            <ul>
              {openPulls.map((pull) => (
                <li key={pull.number}>
                  <a href={pull.url}>PR {pull.number}</a> {pull.title}
                </li>
              ))}
            </ul>
          ) : (
            <p>No open pull requests.</p>
          )}
        </div>
        <div className="promise">
          <h3>Board counts</h3>
          <p>
            {done} done · {open} open rows on the board{asOf ? `, as of ${asOf}` : ''}.
          </p>
        </div>
      </div>
    </>
  );
}
