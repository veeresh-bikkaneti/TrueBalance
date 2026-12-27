import { progress } from '../data/boardChart';
import type { Loaded } from '../data/loadSite';
import { prettyDate } from '../data/stops';
import { deliverySentence } from '../data/wording';
import './progress.css';

const SEVS = ['Must', 'Should', 'Could'];

/** The bar is decoration for the eye: the same numbers are written as text right beside it. */
function Meter({ percent }: { percent: number }) {
  return (
    <div className="life" aria-hidden="true">
      <span style={{ width: `${percent}%` }} />
    </div>
  );
}

/** How far along the board is, and what is left, counted from the board that was just read. */
export function Progress({ data }: { data: Loaded }) {
  const { whole, launch, open } = progress(data.board);
  const tallest = Math.max(1, ...open.map((column) => column.total));
  const { builtOn } = data.boardSource;
  return (
    <section className="prog" aria-label="Progress">
      <article className="prog__card prog__card--whole">
        <h2>Whole board</h2>
        <p className="prog__figure">{whole.percent}%</p>
        <Meter percent={whole.percent} />
        <p className="prog__text">
          {whole.done} done of {whole.total} rows
        </p>
        {builtOn !== undefined && (
          <p className="prog__source">from the built copy{builtOn ? `, ${prettyDate(builtOn)}` : ''}</p>
        )}
      </article>
      <article className="prog__card prog__card--launch">
        <h2>Launch scope</h2>
        <p className="prog__figure">{launch.percent}%</p>
        <Meter percent={launch.percent} />
        <p className="prog__text">
          {launch.left} rows left. {deliverySentence(data.board)}
        </p>
      </article>
      <article className="prog__card prog__card--left">
        <h2>What is left, by kind</h2>
        <ul className="histo__key" aria-hidden="true">
          {SEVS.map((sev) => (
            <li key={sev} className={`histo__swatch histo--${sev}`}>
              {sev}
            </li>
          ))}
        </ul>
        <div className="histo" aria-hidden="true">
          {open.map((column) => (
            <div key={column.kind} className="histo__column">
              <strong>{column.total}</strong>
              <div className="histo__stack" style={{ height: `${(column.total / tallest) * 100}%` }}>
                {SEVS.filter((sev) => column.stack[sev]).map((sev) => (
                  <span key={sev} className={`histo--${sev}`} style={{ flexGrow: column.stack[sev] }}>
                    {column.stack[sev]}
                  </span>
                ))}
              </div>
              <span className="histo__label">{column.label}</span>
            </div>
          ))}
        </div>
        <table className="prog__table">
          <caption>Open rows by kind and severity</caption>
          <thead>
            <tr>
              <th scope="col">Kind</th>
              {SEVS.map((sev) => (
                <th key={sev} scope="col">
                  {sev}
                </th>
              ))}
              <th scope="col">Total</th>
            </tr>
          </thead>
          <tbody>
            {open.map((column) => (
              <tr key={column.kind}>
                <th scope="row">{column.label}</th>
                {SEVS.map((sev) => (
                  <td key={sev}>{column.stack[sev]}</td>
                ))}
                <td>{column.total}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </article>
    </section>
  );
}
