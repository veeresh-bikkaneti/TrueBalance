import { rollUp } from '../data/features';
import type { Loaded } from '../data/loadSite';
import { Footer, Header, useView } from '../shell/shell';
import { mission, useSiteData } from '../shell/useSiteData';

/** Feature map: which visitor-facing feature is built from which work, shipped vs coming. */
export function FeatureMapPage() {
  const { data, error } = useSiteData();
  return (
    <>
      <Header active="Feature map" />
      <main className="main">
        {!data && !error && <p className="oops">Reading the board…</p>}
        {error && <p className="oops">The data did not load ({error}).</p>}
        {data && <Body data={data} />}
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
    </>
  );
}

function Body({ data }: { data: Loaded }) {
  const { tech } = useView();
  const features = rollUp(mission.worksToday, data.board);
  const waves: string[] = [];
  for (const chunk of data.board.chunks) {
    if (chunk.wave === 'Now' || chunk.wave === 'Every wave') continue;
    if (!waves.includes(chunk.wave)) waves.push(chunk.wave);
  }
  return (
    <>
      <section className="masthead">
        <h1 className="masthead__title">The feature map</h1>
        <details className="about">
          <summary>About this page</summary>
          <p className="masthead__lede">
            The features above the fold are what a visitor can use today; the ones below are coming.
            Tech view names the tickets and the PR that closed each one.
          </p>
        </details>
      </section>

      <h2 className="sec">Shipped and nearly shipped</h2>
      <div className="feats-grid">
        {features.map((feature) => (
          <article key={feature.title} className="panel">
            <h3 className="feat__title">{feature.title}</h3>
            <p className="panel__body">{feature.benefit}</p>
            <p className="panel__date">{feature.complete ? 'Works today' : 'Almost done'}</p>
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
                            <a href={`https://github.com/veeresh-bikkaneti/TrueBalance/pull/${pr}`}>PR {pr}</a>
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
        {waves.map((wave) => {
          const chunks = data.board.chunks.filter((chunk) => chunk.wave === wave);
          const tickets = chunks.flatMap((chunk) => chunk.tickets);
          return (
            <article key={wave} className="panel panel--coming">
              <p className="panel__eyebrow">{wave}</p>
              <h3 className="feat__title">{mission.waveGoals[wave] ?? chunks[0]?.title ?? wave}</h3>
              <p className="panel__body">
                {chunks
                  .map((chunk) => chunk.title.replace(/^Chunk \d+ /, '').replace(/\b(?:FT|BG|TD)-\d+\b/g, '').replace(/\s+/g, ' ').trim())
                  .filter(Boolean)
                  .join(' · ')}
              </p>
              {tech && (
                <div className="pills">
                  {tickets.map((id) => (
                    <span key={id} className={`pill ${data.board.byId.get(id)?.done ? 'pill--done' : ''}`}>
                      {id}
                    </span>
                  ))}
                </div>
              )}
            </article>
          );
        })}
      </div>
    </>
  );
}
