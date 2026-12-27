import { useEffect, useState } from 'react';

import { ApiError, api } from '../../shared/api';

interface CostOfGoods {
  year: number;
  applies: boolean;
  purchases: number;
  method: 'cost' | 'lowerOfCostOrMarket' | 'other' | null;
  methodChanged: boolean | null;
  openingInventory: number;
  labor: number;
  materials: number;
  otherCosts: number;
  closingInventory: number;
  line35: number;
  line40: number;
  line41: number;
  line42: number;
  /** Set when an inventory account owns lines 35 and 41; the typed ones are kept but not used. */
  inventoryAccounts: string | null;
  /** The same year-end count warnings the report carries. */
  warnings: string[];
}

type Amount = 'openingInventory' | 'labor' | 'materials' | 'otherCosts' | 'closingInventory';

const METHODS = [
  { value: 'cost', label: 'Cost' },
  { value: 'lowerOfCostOrMarket', label: 'Lower of cost or market' },
  { value: 'other', label: 'Other (explain to your CPA)' },
] as const;

const FIELDS: { key: Amount; label: string; hint?: string }[] = [
  { key: 'openingInventory', label: 'Line 35 · Inventory at start of year', hint: "If not last year's closing inventory, tell your CPA why" },
  { key: 'labor', label: 'Line 37 · Cost of labor', hint: "Don't include pay to yourself" },
  { key: 'materials', label: 'Line 38 · Materials and supplies' },
  { key: 'otherCosts', label: 'Line 39 · Other costs' },
  { key: 'closingInventory', label: 'Line 41 · Inventory at end of year' },
];

const target = { display: 'inline-flex', alignItems: 'center', gap: 8, minHeight: 44, minWidth: 44 } as const;
const dollars = (cents: number) => {
  const text = (Math.abs(cents) / 100).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  return `${cents < 0 ? '-' : ''}$${text}`;
};

/** Whole cents, or null when the text is not a plain amount. An empty box counts as zero. */
function cents(text: string): number | null {
  const clean = text.replace(/[$,\s]/g, '');
  if (clean === '') return 0;
  return /^\d{1,12}(\.\d{1,2})?$/.test(clean) ? Math.round(Number(clean) * 100) : null;
}

/** Schedule C Part III: purchases come from the posted books, the rest is typed and saved per tax year. */
export function CostOfGoodsPartThree({ year, onSaved }: { year: number; onSaved: () => void }) {
  const [info, setInfo] = useState<CostOfGoods | null>(null);
  const [typed, setTyped] = useState<Record<Amount, string>>({ openingInventory: '', labor: '', materials: '', otherCosts: '', closingInventory: '' });
  const [status, setStatus] = useState('');
  const [reads, setReads] = useState(0);

  useEffect(() => {
    setInfo(null);
    setStatus('');
  }, [year]);

  useEffect(() => {
    let active = true;
    api<CostOfGoods>(`/reports/cost-of-goods?year=${year}`)
      .then((data) => {
        if (!active || typeof data.purchases !== 'number') return;
        setInfo(data);
        const text = (key: Amount) => data[key].toFixed(2);
        setTyped({
          openingInventory: text('openingInventory'), labor: text('labor'), materials: text('materials'),
          otherCosts: text('otherCosts'), closingInventory: text('closingInventory'),
        });
      })
      .catch((error: unknown) => {
        if (active) setStatus(error instanceof ApiError ? error.message : 'Part III could not be loaded.');
      });
    return () => {
      active = false;
    };
  }, [year, reads]);

  if (info === null) return status === '' ? null : <p aria-live="polite">{status}</p>;
  if (!info.applies) return null;

  const accounts = info.inventoryAccounts;
  const held: Partial<Record<Amount, number>> =
    accounts === null ? {} : { openingInventory: info.line35, closingInventory: info.line41 };
  const open = FIELDS.filter((field) => held[field.key] === undefined);
  const bad = open.filter((field) => cents(typed[field.key]) === null);
  const of = (key: Amount) => (held[key] === undefined ? (cents(typed[key]) ?? 0) : Math.round(info[key] * 100));
  const purchases = Math.round(info.purchases * 100);
  // Lines 40 and 42 come from the server, so they match the report. Unsaved boxes say so.
  const unsaved = open.some((field) => cents(typed[field.key]) !== Math.round(info[field.key] * 100));

  const save = () => {
    setStatus('');
    const body = {
      method: info.method,
      methodChanged: info.methodChanged,
      ...Object.fromEntries(FIELDS.map((field) => [field.key, of(field.key) / 100])),
    };
    api(`/reports/cost-of-goods?year=${year}`, { method: 'PUT', body })
      .then(() => {
        setStatus('Part III saved.');
        setReads((count) => count + 1);
        onSaved();
      })
      .catch((error: unknown) => setStatus(error instanceof ApiError ? error.message : 'Part III was not saved.'));
  };

  return (
    <div role="group" aria-labelledby="scm-part3-heading">
      <h3 id="scm-part3-heading">Part III · Cost of goods sold, {year}</h3>
      <p className="reports-note">Fill this in only if you keep goods to sell. It covers the whole tax year.</p>
      <p className="reports-note">
        Not every seller must keep inventory: a small business taxpayer that is not a tax shelter can choose not to, with a method that still reflects income (
        <a className="help-link" href="https://www.irs.gov/publications/p334" target="_blank" rel="noreferrer">Pub 334</a>). Ask your CPA.
      </p>
      <fieldset>
        <legend>Line 33 · How do you value closing inventory?</legend>
        {METHODS.map((method) => (
          <label key={method.value} style={target}>
            <input type="radio" name="scm-method" checked={info.method === method.value} onChange={() => setInfo({ ...info, method: method.value })} />
            {method.label}
          </label>
        ))}
      </fieldset>
      <fieldset>
        <legend>Line 34 · Any change in how you count quantities, costs or values between opening and closing inventory?</legend>
        {[true, false].map((value) => (
          <label key={String(value)} style={target}>
            <input type="radio" name="scm-method-changed" checked={info.methodChanged === value} onChange={() => setInfo({ ...info, methodChanged: value })} />
            {value ? 'Yes' : 'No'}
          </label>
        ))}
      </fieldset>
      {FIELDS.map((field) => (
        <div key={field.key}>
          <label style={{ ...target, flexWrap: 'wrap' }}>
            {field.label}
            <input
              type="text"
              inputMode="decimal"
              value={held[field.key]?.toFixed(2) ?? typed[field.key]}
              readOnly={held[field.key] !== undefined}
              aria-invalid={bad.includes(field)}
              aria-describedby={field.hint ? `scm-${field.key}-hint` : undefined}
              onChange={(event) => setTyped({ ...typed, [field.key]: event.target.value })}
            />
          </label>
          {held[field.key] === undefined ? (
            field.hint && <p className="reports-note" id={`scm-${field.key}-hint`}>{field.hint}</p>
          ) : (
            <>
              <p className="reports-note" id={field.hint ? `scm-${field.key}-hint` : undefined}>
                From account {accounts}; post your year-end count against Cost of Goods Sold (5000).
              </p>
              {info[field.key] !== 0 && info[field.key] !== held[field.key] && (
                <p className="reports-note">
                  You typed {dollars(Math.round(info[field.key] * 100))} for line {field.key === 'openingInventory' ? 35 : 41}. The
                  report uses the account instead.
                </p>
              )}
            </>
          )}
          {field.key === 'openingInventory' && (
            <p className="reports-note">Line 36 · Purchases from your posted books{accounts !== null && ', counting the change in inventory'}, less items you took
              for personal use: {dollars(purchases)}</p>
          )}
        </div>
      ))}
      <p>
        Line 40 (35 through 39): {dollars(Math.round(info.line40 * 100))} · Line 42 (40 minus 41):{' '}
        {dollars(Math.round(info.line42 * 100))} · goes to line 4: {dollars(Math.round(info.line42 * 100))}
      </p>
      {unsaved && <p className="reports-note">Save to update line 42.</p>}
      {accounts !== null && info.line35 !== 0 && info.line35 === info.line41 && (
        <p className="reports-note">Start and end inventory are the same. Post your year-end count against Cost of Goods Sold (5000).</p>
      )}
      {info.warnings?.map((warning) => (
        <p key={warning} className="reports-note">{warning}</p>
      ))}
      <p className="reports-note">
        The typed amounts are saved for this tax year and are not posted. Type only costs you did not post anywhere else, or
        they count twice.
      </p>
      <a href="https://www.irs.gov/pub/irs-pdf/f1040sc.pdf" target="_blank" rel="noreferrer" style={target}>
        Schedule C [Moderate 1/1]
      </a>
      {bad.length > 0 && <p role="alert">Use dollars and cents, like 1200.00, in: {bad.map((field) => field.label).join(', ')}.</p>}
      <button type="button" className="btn" disabled={bad.length > 0} onClick={save}>
        Save Part III
      </button>
      {status !== '' && <p aria-live="polite">{status}</p>}
    </div>
  );
}
