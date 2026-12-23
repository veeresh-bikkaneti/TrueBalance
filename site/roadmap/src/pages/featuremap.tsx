import { rollUp } from '../data/features';
import type { Loaded } from '../data/loadSite';
import { upcoming } from '../data/wording';
import { Footer, Header, useView } from '../shell/shell';
import { siteUrl } from '../shell/site';
import { mission, useSiteData } from '../shell/useSiteData';

/**
 * Feature map: the one place the feature cards are shown in full. Product view reads the title,
 * the benefit, the status and what is still being improved; Tech view adds the tickets with
 * their PR links, the wave names, and the story map that ties screens to the work behind them.
 */
export function FeatureMapPage() {
  const { data, error } = useSiteData();
  return (
    <>
      <Header active="Feature map" views />
      <main className="main">
        {!data && !error && <p className="oops">Reading the board…</p>}
        {error && <p className="oops">The data did not load ({error}).</p>}
        {data && <Body data={data} />}
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
    </>
  );
}

const prLink = (n: number) => `https://github.com/veeresh-bikkaneti/TrueBalance/pull/${n}`;

function Body({ data }: { data: Loaded }) {
  const { tech } = useView();
  const features = rollUp(mission.worksToday, data.board, mission.stillImproving);
  const waves = upcoming(data.board, mission);
  return (
    <>
      <section className="masthead">
        <h1 className="masthead__title">The feature map</h1>
        <p className="masthead__lede">
          Each feature says whether it works today and what is still being improved. The work still to
          come is below.
        </p>
      </section>

      <h2 className="sec">What works today</h2>
      <div className="feats-grid">
        {features.map((feature) => (
          <article key={feature.title} className="panel">
            <h3 className="feat__title">{feature.title}</h3>
            <p className="panel__body">{feature.benefit}</p>
            <p className="panel__date">{feature.status}</p>
            {feature.improving.map((line) => (
              <p key={line} className="panel__note">
                Still improving: {line}
              </p>
            ))}
            {tech && (
              <ul className="plates">
                {feature.ids.map((id) => {
                  const row = data.board.byId.get(id);
                  const pr = row?.prs[0];
                  return (
                    <li key={id} className={row?.done ? 'plate plate--done' : 'plate'}>
                      <span className="plate__id">{id}</span>
                      <span className="plate__gap">
                        {row?.gap || 'no gap line on the board'}
                        {pr ? (
                          <>
                            {' · '}
                            <a href={prLink(pr)}>PR {pr}</a>
                          </>
                        ) : null}
                      </span>
                    </li>
                  );
                })}
              </ul>
            )}
          </article>
        ))}
      </div>

      <h2 className="sec">Coming next</h2>
      <div className="feats-grid">
        {waves.map((wave) => (
          <article key={wave.wave} className="panel panel--coming">
            {tech && <p className="panel__eyebrow">{wave.wave}</p>}
            <h3 className="feat__title">{wave.goal}</h3>
            {wave.detail && <p className="panel__body">{wave.detail}</p>}
            {tech && (
              <div className="pills">
                {wave.tickets.map((id) => (
                  <span key={id} className={`pill ${data.board.byId.get(id)?.done ? 'pill--done' : ''}`}>
                    {id}
                  </span>
                ))}
              </div>
            )}
          </article>
        ))}
      </div>

      {tech && <StoryMap data={data} />}
    </>
  );
}

/** Tech view: each screen with the features and the open work behind it, and open work with no screen yet. */
function StoryMap({ data }: { data: Loaded }) {
  const demos = data.board.demos;
  const covered = new Set(demos.flatMap((demo) => demo.tickets.map((id) => data.board.byId.get(id)?.feature)));
  const withoutScreen = data.board.rows.filter((row) => row.kind === 'FT' && !row.done && !covered.has(row.feature));
  return (
    <>
      <h2 className="sec">Story map</h2>
      <p className="sub">
        Left to right is the path a user takes through the app. Under each screen are the features behind
        it and the work still open on that feature. The last column is open work that has no screen yet.
      </p>
      <div className="smap" style={{ ['--n' as string]: demos.length + 1 }}>
        {demos.map((demo) => (
          <section key={demo.id} className="scol">
            <a href={siteUrl(demo.page)}>
              {demo.id} {demo.name}
              <small>{demo.screens.length} screens</small>
            </a>
            {demo.tickets.map((id) => {
              const row = data.board.byId.get(id);
              if (!row) return null;
              return (
                <div key={id} className="sf">
                  <b>{row.feature}</b>
                  <div className="pills">
                    <span className={`pill ${row.done ? 'pill--done' : ''}`}>{id}</span>
                  </div>
                </div>
              );
            })}
          </section>
        ))}
        <section className="scol next">
          <div className="hd">
            No screen yet
            <small>Open product work in the Now and Next epics that no mockup covers yet</small>
          </div>
          {withoutScreen.map((row) => (
            <div key={row.id} className="sf">
              <b>{row.feature}</b>
              <div className="pills">
                <span className={`pill ${row.severity === 'Must' ? 'pill--must' : ''}`}>{row.id}</span>
              </div>
            </div>
          ))}
        </section>
      </div>
    </>
  );
}
