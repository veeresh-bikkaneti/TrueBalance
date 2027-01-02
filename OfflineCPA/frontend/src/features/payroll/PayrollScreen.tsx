import { useEffect, useState } from 'react';

import '../../shared/guided-flow.css';
import { errorText, usd } from '../../shared/guided/helpers';
import { downloadPayrollYearCsv, getPayrollYear, type PayrollYearSummary } from './api';
import { PayRunForm, PayTaxesForm } from './PayrollForms';

/** Last calendar year: at year-end the year that just closed is the one people want. */
const DEFAULT_YEAR = new Date().getFullYear() - 1;
const YEARS = [0, 1, 2, 3, 4].map((back) => DEFAULT_YEAR - back);

/** Year-end view: W-2 totals, Form 941 and 940 totals, paying payroll taxes, and recording a run. Nothing posts until Save. */
export function PayrollScreen() {
  const [year, setYear] = useState(DEFAULT_YEAR);
  const [summary, setSummary] = useState<PayrollYearSummary | null>(null);
  const [loadError, setLoadError] = useState('');
  const [savedText, setSavedText] = useState('');
  const [exportError, setExportError] = useState('');

  const exportTotals = async () => {
    setExportError('');
    try {
      await downloadPayrollYearCsv(year);
    } catch (error: unknown) {
      setExportError(errorText(error));
    }
  };

  useEffect(() => {
    let active = true;
    setSummary(null);
    setLoadError('');
    getPayrollYear(year)
      .then((data) => {
        if (active) setSummary(data);
      })
      .catch((error: unknown) => {
        if (active) setLoadError(errorText(error));
      });
    return () => {
      active = false;
    };
  }, [year]);

  const refresh = () => {
    getPayrollYear(year)
      .then(setSummary)
      .catch((error: unknown) => setLoadError(errorText(error)));
  };

  const saved = (text: string) => {
    setSavedText(text);
    refresh();
  };

  return (
    <section className="guided payroll" aria-labelledby="payroll-h">
      <div className="head">
        <h2 id="payroll-h">Payroll year-end and paying payroll taxes</h2>
        <span className="chip">Board row BG-376</span>
      </div>
      <p className="lede">W-2 and Form 941/940 totals from the runs you posted, and one step to pay what was withheld.</p>

      <div className="gf-fields">
        <label className="gf-field">
          Tax year
          <select value={year} onChange={(event) => setYear(Number(event.target.value))}>
            {YEARS.map((y) => (
              <option key={y} value={y}>
                {y}
              </option>
            ))}
          </select>
        </label>
      </div>

      {savedText && <p role="status" className="muted">{savedText}</p>}
      {loadError && <p role="alert" className="error-line">{loadError}</p>}

      {summary === null ? (
        !loadError && <p className="muted">Loading…</p>
      ) : (
        <>
          <div className="gf-stats">
            <div className="gf-stat">
              <span>Wages paid in {summary.year}</span>
              <strong>{usd(summary.wagesPaid)}</strong>
            </div>
            <div className="gf-stat">
              <span>Payroll taxes still owed</span>
              <strong>{usd(summary.totalOwed)}</strong>
            </div>
            <div className="gf-stat">
              <span>Posted payroll runs</span>
              <strong>{summary.runCount}</strong>
            </div>
          </div>

          {summary.runCount === 0 ? (
            <p className="muted">No payroll runs posted for {summary.year} yet. Record a payroll run below.</p>
          ) : (
            <>
              <h3>W-2 totals for each person</h3>
              <div className="wrapx">
                <table>
                  <caption>Added up from your posted payroll runs. Check them against the W-2s your payroll service files.</caption>
                  <thead>
                    <tr>
                      <th scope="col">Person</th>
                      <th scope="col" className="num">Wages (box 1)</th>
                      <th scope="col" className="num">Federal tax withheld (box 2)</th>
                      <th scope="col" className="num">Social security wages (box 3)</th>
                      <th scope="col" className="num">Social security tax withheld (box 4)</th>
                      <th scope="col" className="num">Medicare wages (box 5)</th>
                      <th scope="col" className="num">Medicare tax withheld (box 6)</th>
                    </tr>
                  </thead>
                  <tbody>
                    {summary.people.map((p) => (
                      <tr key={p.personLabel ?? 'Needs details'}>
                        <td data-label="Person">
                          {p.personLabel ?? 'Needs details'}
                          {p.needsDetails && <span className="muted"> (some runs need details)</span>}
                        </td>
                        <td data-label="Wages (box 1)" className="num">{usd(p.box1Wages)}</td>
                        <td data-label="Federal tax withheld (box 2)" className="num">{usd(p.box2FederalWithheld)}</td>
                        <td data-label="Social security wages (box 3)" className="num">{usd(p.box3SocialSecurityWages)}</td>
                        <td data-label="Social security tax withheld (box 4)" className="num">{usd(p.box4SocialSecurityWithheld)}</td>
                        <td data-label="Medicare wages (box 5)" className="num">{usd(p.box5MedicareWages)}</td>
                        <td data-label="Medicare tax withheld (box 6)" className="num">{usd(p.box6MedicareWithheld)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <h3>Form 941 totals by quarter</h3>
              <div className="wrapx">
                <table>
                  <caption>Each quarter is checked against the runs posted in it.</caption>
                  <thead>
                    <tr>
                      <th scope="col">Quarter</th>
                      <th scope="col" className="num">Wages</th>
                      <th scope="col" className="num">Federal tax withheld</th>
                      <th scope="col" className="num">Social security and Medicare, both halves</th>
                      <th scope="col">Posted runs</th>
                    </tr>
                  </thead>
                  <tbody>
                    {summary.quarters.map((q) => (
                      <tr key={q.quarter}>
                        <td data-label="Quarter">Q{q.quarter}</td>
                        <td data-label="Wages" className="num">{usd(q.wages)}</td>
                        <td data-label="Federal tax withheld" className="num">{usd(q.federalWithheld)}</td>
                        <td data-label="Social security and Medicare, both halves" className="num">
                          {usd(q.socialSecurityAndMedicare)}
                        </td>
                        <td data-label="Posted runs">
                          {q.matches ? <span className="pill ok">Matches</span> : <span className="pill warn">Totals do not match</span>}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {summary.quarters
                .filter((q) => !q.matches)
                .map((q) => (
                  <p key={q.quarter} role="alert" className="error-line">
                    Q{q.quarter} does not match the books: the runs record {usd(q.recordedLines)} withheld, and the payroll liability
                    accounts hold {usd(q.ledgerCredits)}. A payroll entry posted outside the run screen causes this.
                  </p>
                ))}

              <dl>
                <div>
                  <dt>Form 940 (federal unemployment), year total from posted runs</dt>
                  <dd>{usd(summary.form940Total)}</dd>
                </div>
              </dl>
            </>
          )}

          <div className="gf-row">
            <button type="button" className="btn" onClick={() => void exportTotals()}>
              Export year-end totals
            </button>
          </div>
          {exportError && <p role="alert" className="error-line">{exportError}</p>}

          <details className="gf-form" open>
            <summary className="btn">Pay payroll taxes</summary>
            <PayTaxesForm year={summary.year} summary={summary} onSaved={saved} />
          </details>

          <details className="gf-form">
            <summary className="btn">Record a payroll run</summary>
            <PayRunForm summary={summary} onSaved={saved} />
          </details>
        </>
      )}
    </section>
  );
}
