import type { Loaded } from '../data/loadSite';
import { Footer, Header } from '../shell/shell';
import { useSiteData } from '../shell/useSiteData';

/**
 * The screen demos: the approved mockups and the story map behind them. This is Tech-view
 * material (it names tickets) in both views, so the toggle is hidden here, never inert.
 */
export function DemosPage() {
  const { data, error } = useSiteData();
  return (
    <>
      <Header active="Screens" hideToggle />
      <main className="main">
        {!data && !error && <p className="oops">Reading the board…</p>}
        {error && <p className="oops">The data did not load ({error}).</p>}
        {data && <Body data={data} />}
      </main>
      <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />
    </>
  );
}

const demoHref = (page: string) => `../demo/${page.replace(/^demo\//, '')}`;

function Body({ data }: { data: Loaded }) {
  const demos = data.board.demos;
  if (!demos.length) {
    return (
      <>
        <h2 className="sec">Screen demos</h2>
        <p className="sub">The Demo screens table is missing from the board file.</p>
      </>
    );
  }
  return (
    <>
      <h2 className="sec">Screen demos</h2>
      <p className="sub">
        The approved mockups for each release, as drawn before any code. Open one full size, or
        read the story map below to see which epics, features and tickets built each screen.
      </p>
      <div className="demos">
        {demos.map((demo) => {
          const tickets = demo.tickets.map((id) => data.board.byId.get(id)).filter(Boolean);
          const built = tickets.length > 0 && tickets.every((row) => row?.done);
          return (
            <a key={demo.id} className="demo" href={demoHref(demo.page)}>
              <img
                className="thumb"
                src={`../demo/thumbs/${demo.page.slice(5).replace(/\.html$/, '.jpg')}`}
                alt=""
                loading="lazy"
                width={640}
                height={640}
              />
              <div>
                <h3>{demo.name}</h3>
                <p>{demo.screens.join(' → ')}</p>
                <span className={`state${built ? '' : ' rev'}`}>{built ? 'Built' : 'In flight'}</span>
                <div className="pills">
                  {demo.tickets.map((id) => (
                    <span key={id} className={`pill ${data.board.byId.get(id)?.done ? 'pill--done' : ''}`}>
                      {id}
                    </span>
                  ))}
                </div>
              </div>
            </a>
          );
        })}
      </div>

      <h2 className="sec" style={{ marginTop: 34 }}>
        Story map
      </h2>
      <p className="sub">
        Left to right is the path a user takes through the app. Under each screen are the features
        behind it and the work still open on that feature. The last column is open work that has no
        screen yet.
      </p>
      <div className="smap" style={{ ['--n' as string]: demos.length + 1 }}>
        {demos.map((demo) => (
          <section key={demo.id} className="scol">
            <a href={demoHref(demo.page)}>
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
          {openWithoutScreen(data).map((row) => (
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

/** Open feature work whose feature no demo screen's tickets share. */
function openWithoutScreen(data: Loaded): Loaded['board']['rows'] {
  const covered = new Set(data.board.demos.flatMap((demo) => demo.tickets.map((id) => data.board.byId.get(id)?.feature)));
  return data.board.rows.filter((row) => row.kind === 'FT' && !row.done && !covered.has(row.feature));
}
