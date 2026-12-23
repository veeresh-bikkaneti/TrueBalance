import { TRUST_PAGE, type Publication } from '../data/loadSite';
import { Footer, Header } from '../shell/shell';
import { siteUrl } from '../shell/site';
import { mission, useSiteData } from '../shell/useSiteData';
import { DownloadAction } from '../ui/DownloadAction';
import content from '../content/home.json';

/**
 * Home: the approved mockup, ported as it is (docs/mockups/site-home.html). One version for
 * everyone, so the stored view never changes it. It renders in full before any data arrives;
 * only the download action waits on the publication state.
 */
export function HomePage() {
  const { data, error } = useSiteData();
  const publication: Publication | undefined = data ? data.publication : error ? { state: 'unknown' } : undefined;
  const c = content;
  return (
    <>
      <Header active="Home" />
      <main className="home">
        <section className="hero">
          <div className="hero__top">
            <div>
              <h1>{c.title}</h1>
              <p className="hero__what">{c.hero.what}</p>
              <div className="actions">
                <DownloadAction publication={publication} />
              </div>
              <p className="fine">{c.hero.fine}</p>
            </div>
            <figure>
              <div className="screen">
                <img src={siteUrl(c.hero.figure.src)} width={c.hero.figure.width} height={c.hero.figure.height} alt={c.hero.figure.alt} />
              </div>
              <figcaption>{c.hero.figure.caption}</figcaption>
            </figure>
          </div>
          <dl className="tie">
            {c.hero.tie.map((line, index) => (
              <div key={line.label} className={index === c.hero.tie.length - 1 ? 'tie__zero' : undefined}>
                <dt>{line.label}</dt>
                <dd>{line.value}</dd>
              </div>
            ))}
          </dl>
          <p className="hero__close">{c.hero.close}</p>
        </section>

        <section className="band">
          <h2>{c.who.title}</h2>
          <p className="band__intro">{c.who.intro}</p>
          <dl className="who">
            {c.who.rows.map((row) => (
              <div key={row.term}>
                <dt>{row.term}</dt>
                <dd>{row.detail}</dd>
              </div>
            ))}
          </dl>
        </section>

        <section className="band">
          <h2>{c.how.title}</h2>
          <div className="how">
            <ol className="steps">
              {c.how.steps.map((step) => (
                <li key={step.title}>
                  <h3>{step.title}</h3>
                  <p>{step.body}</p>
                </li>
              ))}
            </ol>
            <figure>
              <div className="screen">
                <img src={siteUrl(c.how.figure.src)} width={c.how.figure.width} height={c.how.figure.height} loading="lazy" alt={c.how.figure.alt} />
              </div>
              <figcaption>{c.how.figure.caption}</figcaption>
            </figure>
          </div>
        </section>

        <section className="band">
          <h2>{c.promises.title}</h2>
          <table className="trust">
            <thead>
              <tr>
                <th scope="col">{c.promises.columns[0]}</th>
                <th scope="col">{c.promises.columns[1]}</th>
              </tr>
            </thead>
            <tbody>
              {mission.home.trust.map((row) => (
                <tr key={row.promise}>
                  <th scope="row">{row.promise}</th>
                  <td>{row.check}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="after">
            <a href={TRUST_PAGE}>{c.promises.readFull}</a>
          </p>
        </section>

        <section className="band">
          <h2>{c.checks.title}</h2>
          <div className="checks">
            {c.checks.items.map((item) => (
              <div key={item.title}>
                <h3>{item.title}</h3>
                <p>{item.body}</p>
                {item.code ? <code>{item.code}</code> : null}
              </div>
            ))}
          </div>
          <div className="actions">
            <DownloadAction publication={publication} />
          </div>
        </section>
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
    </>
  );
}
