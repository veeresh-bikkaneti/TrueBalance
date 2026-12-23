import type { Loaded } from '../data/loadSite';
import { Footer, Header } from '../shell/shell';
import { siteUrl } from '../shell/site';
import { useSiteData } from '../shell/useSiteData';
import content from '../content/screens.json';

const CAPTION = content.caption;
const sentences: Record<string, string> = content.demos.sentences;

/**
 * Screens: the four app captures first, each with what it helps you do, then the approved
 * drawings as clickable examples. No ticket IDs, no story map, no view toggle: this page is for
 * a visitor in either view.
 */
export function DemosPage() {
  const { data, error } = useSiteData();
  return (
    <>
      <Header active="Screens" />
      <main className="main">
        <section className="masthead">
          <h1 className="masthead__title">{content.title}</h1>
        </section>
        <p className="sub caption">{CAPTION}</p>

        <div className="captures">
          {content.captures.map((capture) => (
            <article key={capture.src} className="capture">
              <h2 className="capture__title">{capture.heading}</h2>
              <p className="capture__body">{capture.body}</p>
              <figure className="screen">
                <img src={siteUrl(capture.src)} width={capture.width} height={capture.height} loading="lazy" alt={capture.alt} />
              </figure>
            </article>
          ))}
        </div>

        <h2 className="sec">{content.demos.intro}</h2>
        <p className="sub">{content.demos.lede}</p>
        {!data && !error && <p className="oops">Reading the list of drawings…</p>}
        {error && <p className="oops">The list of drawings did not load ({error}).</p>}
        {data && <Drawings data={data} />}
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
    </>
  );
}

/** One card per approved drawing in the board's Demo screens table, in the table's order. */
function Drawings({ data }: { data: Loaded }) {
  if (!data.board.demos.length) {
    return <p className="oops">The Demo screens table is missing from the board file.</p>;
  }
  return (
    <div className="drawings">
      {data.board.demos.map((demo) => {
        const file = demo.page.replace(/^demo\//, '');
        const name = file.replace(/\.html$/, '');
        return (
          <a key={demo.id} className="drawing" href={siteUrl(demo.page)}>
            <img src={siteUrl(`shots/demo-${name}.webp`)} width={1200} height={800} loading="lazy" alt="" />
            <h3>{demo.name}</h3>
            <p>{sentences[file] ?? ''}</p>
          </a>
        );
      })}
    </div>
  );
}
