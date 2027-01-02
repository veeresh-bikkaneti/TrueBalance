import { useEffect, useState } from 'react';
import './ExamplePanel.css';
import type { ExampleSpec } from './examplePanelData';

/**
 * The assisted example: one synthetic paper beside the sample values for the form on this screen.
 * Static. Nothing is fetched, stored or sent. Focusing a real field lights the box it reads from.
 */
export function ExamplePanel({ spec }: { spec: ExampleSpec }) {
  const [lit, setLit] = useState<string | null>(null);

  useEffect(() => {
    const onFocusIn = (event: FocusEvent) => {
      const target = event.target;
      const id = target instanceof HTMLElement ? target.id : '';
      setLit(spec.fieldBoxes.get(id) ?? null);
    };
    const onFocusOut = () => setLit(null);
    document.addEventListener('focusin', onFocusIn);
    document.addEventListener('focusout', onFocusOut);
    return () => {
      document.removeEventListener('focusin', onFocusIn);
      document.removeEventListener('focusout', onFocusOut);
    };
  }, [spec]);

  const litClass = (id?: string) => (id !== undefined && id === lit ? ' is-lit' : '');

  return (
    <section className="example-panel" aria-labelledby={`${spec.id}-example-title`}>
      <div className="example-head">
        <h3 id={`${spec.id}-example-title`}>{spec.title}</h3>
        <span className="example-badge">Example</span>
        <span className="example-never">Never saved, never sent.</span>
      </div>
      {spec.intro && <p className="example-intro">{spec.intro}</p>}
      <div className={`example-grid${spec.paper ? ' has-paper' : ''}`}>
        {spec.paper && (
          <div className="example-paper" role="group" aria-label={spec.paperLabel}>
            {spec.paper.map((row, rowIndex) => (
              <div key={rowIndex} id={row.id} className={`example-row${row.header ? ' head' : ''}${litClass(row.id)}`}>
                {row.cells.map((cell, cellIndex) => (
                  <span key={cellIndex} id={cell.id} className={`example-cell${litClass(cell.id)}`}>
                    {cell.text}
                  </span>
                ))}
              </div>
            ))}
          </div>
        )}
        <div className="example-fields">
          {spec.fields.length > 0 && (
            <dl className="example-values">
              {spec.fields.map((field) => (
                <div key={field.label} className="example-value-row">
                  <dt>{field.label}</dt>
                  <dd>{field.value}</dd>
                </div>
              ))}
            </dl>
          )}
          {spec.table && (
            <table className="example-table">
              <thead>
                <tr>
                  {spec.table.head.map((heading) => (
                    <th key={heading} scope="col">{heading}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {spec.table.rows.map((row, rowIndex) => (
                  <tr key={rowIndex}>
                    {row.map((cell, cellIndex) => (
                      <td key={cellIndex}>{cell}</td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>
      {spec.footnote && <p className="example-foot">{spec.footnote}</p>}
    </section>
  );
}
