import { useState } from 'react';
import type { HeaderChoice } from './api';

interface Props {
  lines: HeaderChoice[];
  /** The line used as the header now; -1 when none was found. */
  current: number;
  busy: boolean;
  onUse: (line: number) => void;
}

/** BG-283: the person says which row holds the column names, as drawn in docs/mockups/w5-toggle-and-picker.html. */
export function HeaderRowPicker({ lines, current, busy, onUse }: Props) {
  const [picked, setPicked] = useState(current);
  if (lines.length < 2) return null;
  const width = Math.max(...lines.map((l) => l.cells.length));
  return (
    <details className="header-picker" open={current < 0}>
      <summary>Pick the header row</summary>
      <p className="banner warn">
        {current < 0
          ? 'We found no row that holds the column names. Pick it here if there is one.'
          : `We guessed row ${current + 1} holds the column names. Pick another row if that is wrong.`}
      </p>
      <div className="picker-scroll">
        <table className="preview-table">
          <tbody>
            {lines.map((line, i) => (
              <tr key={i} className={i === picked ? 'pick' : undefined}>
                <td>
                  <label>
                    <input
                      type="radio"
                      name="header-row"
                      checked={i === picked}
                      disabled={!line.canPick || busy}
                      onChange={() => setPicked(i)}
                    />{' '}
                    Row {i + 1}
                  </label>
                </td>
                {line.cells.map((cell, c) => (
                  <td key={c} colSpan={c === line.cells.length - 1 ? width - c : undefined}>
                    {cell}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="muted">Rows above the chosen one are listed as skipped. None of them is posted.</p>
      <div className="picker-actions">
        <button type="button" className="btn btn-quiet" disabled={busy || picked === current} onClick={() => setPicked(current)}>
          Cancel
        </button>
        <button type="button" className="btn btn-primary" disabled={busy || picked === current} onClick={() => onUse(picked)}>
          Use this row
        </button>
      </div>
    </details>
  );
}
