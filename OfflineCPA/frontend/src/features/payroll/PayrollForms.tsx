import { useMemo, useState } from 'react';
import { ExamplePanel } from '../../shared/ExamplePanel';
import { PAYROLL_EXAMPLE } from '../../shared/examplePanelData';

import type { Entry } from '../../shared/EntryChoice';
import { PostingPreview } from '../../shared/PostingPreview';
import { PostOnce } from '../../shared/guided/PostOnce';
import { candidateQuery, dollars, errorText, usd, usePreview } from '../../shared/guided/helpers';
import {
  postPayrollRun,
  previewPayrollTax,
  savePayrollTax,
  type FlowAccount,
  type PayrollForm,
  type PayrollRunBody,
  type PayrollSide,
  type PayrollTaxBody,
  type PayrollTaxType,
  type PayrollWithholdingBody,
  type PayrollYearSummary,
} from './api';

const QUARTERS = [1, 2, 3, 4];

const TAX_TYPES: { value: PayrollTaxType; label: string }[] = [
  { value: 'FederalIncome', label: 'Federal income tax' },
  { value: 'SocialSecurity', label: 'Social Security' },
  { value: 'Medicare', label: 'Medicare' },
  { value: 'StateIncome', label: 'State income tax' },
  { value: 'FederalUnemployment', label: 'Federal unemployment (940)' },
  { value: 'StateUnemployment', label: 'State unemployment' },
  { value: 'Other', label: 'Other' },
];

const accountOptions = (accounts: FlowAccount[]) =>
  accounts.map((account) => (
    <option key={account.accountId} value={account.accountId}>
      {account.code} {account.name}
    </option>
  ));

/* ---------- Pay payroll taxes ---------- */

/** One choice in "What you are paying": a 941 or state quarter, or the 940 year. */
interface PayChoice {
  form: PayrollForm;
  quarter: number | null;
}

/** Encoded as "941-4", "state-2" or "940" so one select can hold every choice. */
function decodeChoice(value: string): PayChoice | null {
  if (value === '') return null;
  const [form, part] = value.split('-');
  return { form: form as PayrollForm, quarter: part === undefined ? null : Number(part) };
}

function choiceLabel(choice: PayChoice, year: number): string {
  if (choice.form === '940') return `Form 940 ${year}`;
  if (choice.form === 'state') return `state income tax Q${choice.quarter} ${year}`;
  return `Form 941 Q${choice.quarter} ${year}`;
}

/** What is still owed for the choice, from the year summary the server computed. */
function owedFor(summary: PayrollYearSummary, choice: PayChoice): number {
  if (choice.form === '940') return summary.owed940;
  const row = summary.quarters.find((q) => q.quarter === choice.quarter);
  if (row === undefined) return 0;
  return choice.form === '941' ? row.owed941 : row.owedStateIncome;
}

/** Pays payroll liability accounts. Preview and Save use the same body; nothing posts until Save. */
export function PayTaxesForm({
  year,
  summary,
  onSaved,
}: {
  year: number;
  summary: PayrollYearSummary;
  onSaved: (text: string) => void;
}) {
  const [choice, setChoice] = useState('');
  const [datePaid, setDatePaid] = useState('');
  const [bankId, setBankId] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [amounts, setAmounts] = useState<Record<string, string>>({});
  const [entry, setEntry] = useState<Entry | null>(null);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');

  const picked = decodeChoice(choice);
  const badAmount = summary.payrollAccounts.some((a) => {
    const raw = (amounts[a.accountId] ?? '').trim();
    return raw !== '' && dollars(raw) === null;
  });

  const body = useMemo<PayrollTaxBody | null>(() => {
    const chosen = decodeChoice(choice);
    if (chosen === null || datePaid === '' || bankId === '' || entry === null) return null;
    if (entry.mode === 'existing' && entry.entryId === '') return null;
    const lines = summary.payrollAccounts.flatMap((a) => {
      const raw = (amounts[a.accountId] ?? '').trim();
      const value = raw === '' ? null : dollars(raw);
      return value !== null && value > 0 ? [{ accountId: a.accountId, amount: value }] : [];
    });
    if (lines.length === 0) return null;
    const confirmationNumber = confirmation.trim();
    return {
      datePaid,
      form: chosen.form,
      year,
      quarter: chosen.quarter,
      paidFromAccountId: bankId,
      lines,
      entry,
      confirmation: confirmationNumber === '' ? null : confirmationNumber,
    };
  }, [choice, datePaid, bankId, confirmation, amounts, entry, summary, year]);

  const total = body === null ? 0 : body.lines.reduce((sum, line) => sum + line.amount, 0);
  const { preview, error: previewError, checking } = usePreview(body, previewPayrollTax);
  const canSave = preview !== null && preview.entry.balances && !saving;

  const reset = () => {
    setChoice('');
    setDatePaid('');
    setBankId('');
    setConfirmation('');
    setAmounts({});
    setEntry(null);
    setSaveError('');
  };

  const save = async () => {
    if (body === null || !canSave || picked === null) return;
    setSaving(true);
    setSaveError('');
    try {
      await savePayrollTax(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    setSaving(false);
    onSaved(`Payment saved. ${usd(total)} paid toward ${choiceLabel(picked, year)}.`);
    reset();
  };

  return (
    <>
      <div className="gf-fields">
        <label className="gf-field">
          What you are paying
          <select value={choice} onChange={(event) => setChoice(event.target.value)}>
            <option value="">Choose one</option>
            {QUARTERS.map((q) => (
              <option key={`941-${q}`} value={`941-${q}`}>
                Form 941 deposit for Q{q}
              </option>
            ))}
            <option value="940">Form 940 for {year}</option>
            {QUARTERS.map((q) => (
              <option key={`state-${q}`} value={`state-${q}`}>
                State income tax withheld for Q{q}
              </option>
            ))}
          </select>
        </label>
        <label className="gf-field">
          Date paid
          <input type="date" value={datePaid} onChange={(event) => setDatePaid(event.target.value)} />
        </label>
        <label className="gf-field">
          Paid from
          <select value={bankId} onChange={(event) => setBankId(event.target.value)}>
            <option value="">Choose one</option>
            {accountOptions(summary.bankAccounts)}
          </select>
        </label>
        <label className="gf-field">
          Confirmation number
          <input type="text" value={confirmation} onChange={(event) => setConfirmation(event.target.value)} />
        </label>
      </div>

      {picked !== null && <p className="muted">Still owed for this choice: {usd(owedFor(summary, picked))}.</p>}

      <div className="wrapx">
        <table>
          <caption>What you owe now, from the liability accounts. Enter what you paid on each one.</caption>
          <thead>
            <tr>
              <th scope="col">Owed on</th>
              <th scope="col" className="num">Balance</th>
              <th scope="col" className="num">Paying now</th>
            </tr>
          </thead>
          <tbody>
            {summary.payrollAccounts.map((a) => (
              <tr key={a.accountId}>
                <td data-label="Owed on">
                  {a.code} {a.name}
                </td>
                <td data-label="Balance" className="num">
                  {usd(a.balance)}
                </td>
                <td data-label="Paying now" className="num">
                  <input
                    type="text"
                    inputMode="decimal"
                    aria-label={`Paying now on ${a.code} ${a.name}`}
                    value={amounts[a.accountId] ?? ''}
                    onChange={(event) => {
                      const value = event.target.value;
                      setAmounts((current) => ({ ...current, [a.accountId]: value }));
                    }}
                  />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {badAmount && <p role="alert" className="error-line">Enter each amount in dollars and cents, like 1600.00.</p>}

      <PostOnce
        name="payroll-tax-entry"
        value={entry}
        onChange={setEntry}
        query={candidateQuery(bankId, total > 0 ? total : null, datePaid)}
      />

      {body !== null && checking && <p className="muted">Checking the entry…</p>}
      {preview !== null && (
        <PostingPreview
          lines={preview.entry.lines}
          debit={preview.entry.debit}
          credit={preview.entry.credit}
          balances={preview.entry.balances}
        />
      )}
      {previewError && <p role="alert" className="error-line">{previewError}</p>}
      {saveError && <p role="alert" className="error-line">{saveError}</p>}

      <p className="muted">
        After saving, the paid accounts show less owed. Paying a liability is not an expense: the expense was posted with each payroll run.
      </p>
      <div className="gf-row">
        <button type="button" className="btn btn-primary" disabled={!canSave} onClick={() => void save()}>
          Save payment
        </button>
        <button type="button" className="btn" onClick={reset}>
          Cancel
        </button>
      </div>
    </>
  );
}

/* ---------- Record a payroll run (approved addition, not in the mockup) ---------- */

interface RunDraft {
  periodStart: string;
  periodEnd: string;
  payDate: string;
  person: string;
  gross: string;
  net: string;
  wageId: string;
  netId: string;
  box1: string;
  box3: string;
  box5: string;
}

const EMPTY_RUN: RunDraft = {
  periodStart: '',
  periodEnd: '',
  payDate: '',
  person: '',
  gross: '',
  net: '',
  wageId: '',
  netId: '',
  box1: '',
  box3: '',
  box5: '',
};

interface LineDraft {
  accountId: string;
  label: string;
  amount: string;
  taxType: PayrollTaxType;
  side: PayrollSide;
  expenseId: string;
}

const EMPTY_LINE: LineDraft = {
  accountId: '',
  label: '',
  amount: '',
  taxType: 'FederalIncome',
  side: 'Employee',
  expenseId: '',
};

/** The POST body, or the sentence to show when a field is missing or wrong. Nothing is sent from here. */
function runBody(run: RunDraft, lines: LineDraft[]): PayrollRunBody | string {
  const gross = dollars(run.gross);
  const net = dollars(run.net);
  if (run.periodStart === '' || run.periodEnd === '') return 'Enter the pay period start and end.';
  if (gross === null || net === null || gross < 0 || net < 0) return 'Enter gross and net pay in dollars and cents.';
  if (run.wageId === '' || run.netId === '') return 'Pick the wage expense account and the account net pay came out of.';

  const rawBoxes = [run.box1, run.box3, run.box5];
  const boxes = rawBoxes.map((raw) => (raw.trim() === '' ? null : dollars(raw)));
  if (rawBoxes.some((raw, i) => raw.trim() !== '' && boxes[i] === null)) {
    return 'Enter the W-2 boxes in dollars and cents, or leave them blank to use gross.';
  }

  const withholdings: PayrollWithholdingBody[] = [];
  for (const line of lines) {
    const amount = dollars(line.amount);
    if (line.accountId === '' || amount === null || amount <= 0) {
      return 'Each withholding line needs a payroll liability account and an amount.';
    }
    if (line.side === 'Employer' && line.expenseId === '') return 'An employer tax line needs its expense account.';
    withholdings.push({
      accountId: line.accountId,
      label: line.label.trim(),
      amount,
      taxType: line.taxType,
      side: line.side,
      expenseAccountId: line.side === 'Employer' ? line.expenseId : null,
    });
  }

  return {
    periodStart: run.periodStart,
    periodEnd: run.periodEnd,
    payDate: run.payDate.trim() === '' ? null : run.payDate,
    personLabel: run.person.trim() === '' ? null : run.person.trim(),
    gross,
    net,
    wageAccountId: run.wageId,
    netAccountId: run.netId,
    box1Wages: boxes[0],
    box3Wages: boxes[1],
    box5Wages: boxes[2],
    withholdings,
  };
}

/** Records one person's run. Save posts the run and its entry together on the server. */
export function PayRunForm({ summary, onSaved }: { summary: PayrollYearSummary; onSaved: (text: string) => void }) {
  const [run, setRun] = useState<RunDraft>(EMPTY_RUN);
  const [lines, setLines] = useState<LineDraft[]>([EMPTY_LINE]);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const setField = (key: keyof RunDraft, value: string) => setRun((current) => ({ ...current, [key]: value }));
  const setLine = (index: number, patch: Partial<LineDraft>) =>
    setLines((current) => current.map((line, i) => (i === index ? { ...line, ...patch } : line)));

  const textField = (label: string, key: keyof RunDraft, type: 'text' | 'date' = 'text', decimal = false) => (
    <label className="gf-field">
      {label}
      <input
        id={`run-${key}`}
        type={type}
        inputMode={decimal ? 'decimal' : undefined}
        value={run[key]}
        onChange={(event) => setField(key, event.target.value)}
      />
    </label>
  );

  const save = async () => {
    const body = runBody(run, lines);
    if (typeof body === 'string') {
      setError(body);
      return;
    }
    setSaving(true);
    setError('');
    try {
      const saved = await postPayrollRun(body);
      setRun(EMPTY_RUN);
      setLines([EMPTY_LINE]);
      setSaving(false);
      onSaved(`Payroll run saved. Gross ${usd(saved.gross)}, net ${usd(saved.net)}.`);
    } catch (failure: unknown) {
      setError(errorText(failure));
      setSaving(false);
    }
  };

  return (
    <>
      <ExamplePanel spec={PAYROLL_EXAMPLE} />
      <div className="gf-fields">
        {textField('Pay period start', 'periodStart', 'date')}
        {textField('Pay period end', 'periodEnd', 'date')}
        {textField('Pay date (blank = period end)', 'payDate', 'date')}
        {textField('Person (a label, never a Social Security number)', 'person')}
        {textField('Gross pay ($)', 'gross', 'text', true)}
        {textField('Net pay ($)', 'net', 'text', true)}
        <label className="gf-field">
          Wage expense account
          <select value={run.wageId} onChange={(event) => setField('wageId', event.target.value)}>
            <option value="">Choose one</option>
            {accountOptions(summary.expenseAccounts)}
          </select>
        </label>
        <label className="gf-field">
          Net pay paid from
          <select value={run.netId} onChange={(event) => setField('netId', event.target.value)}>
            <option value="">Choose one</option>
            {accountOptions(summary.bankAccounts)}
          </select>
        </label>
        {textField('Box 1 wages ($, blank = gross)', 'box1', 'text', true)}
        {textField('Box 3 wages ($, blank = gross)', 'box3', 'text', true)}
        {textField('Box 5 wages ($, blank = gross)', 'box5', 'text', true)}
      </div>

      <p className="muted">Withholding lines. An employee line comes out of gross pay; an employer line is a company cost.</p>
      {lines.map((line, index) => (
        <div className="gf-fields" key={index}>
          <label className="gf-field">
            Payroll liability account
            <select value={line.accountId} onChange={(event) => setLine(index, { accountId: event.target.value })}>
              <option value="">Choose one</option>
              {accountOptions(summary.payrollAccounts)}
            </select>
          </label>
          <label className="gf-field">
            Line label
            <input type="text" value={line.label} onChange={(event) => setLine(index, { label: event.target.value })} />
          </label>
          <label className="gf-field">
            Amount ($)
            <input
              type="text"
              inputMode="decimal"
              value={line.amount}
              onChange={(event) => setLine(index, { amount: event.target.value })}
            />
          </label>
          <label className="gf-field">
            Tax type
            <select value={line.taxType} onChange={(event) => setLine(index, { taxType: event.target.value as PayrollTaxType })}>
              {TAX_TYPES.map((t) => (
                <option key={t.value} value={t.value}>
                  {t.label}
                </option>
              ))}
            </select>
          </label>
          <label className="gf-field">
            Side
            <select value={line.side} onChange={(event) => setLine(index, { side: event.target.value as PayrollSide })}>
              <option value="Employee">Employee (taken from pay)</option>
              <option value="Employer">Employer (company pays)</option>
            </select>
          </label>
          {line.side === 'Employer' && (
            <label className="gf-field">
              Employer expense account
              <select value={line.expenseId} onChange={(event) => setLine(index, { expenseId: event.target.value })}>
                <option value="">Choose one</option>
                {accountOptions(summary.expenseAccounts)}
              </select>
            </label>
          )}
          {lines.length > 1 && (
            <button type="button" className="btn" onClick={() => setLines((current) => current.filter((_, i) => i !== index))}>
              Remove line {index + 1}
            </button>
          )}
        </div>
      ))}
      <div className="gf-row">
        <button type="button" className="btn" onClick={() => setLines((current) => [...current, { ...EMPTY_LINE }])}>
          Add a withholding line
        </button>
      </div>

      {error && <p role="alert" className="error-line">{error}</p>}
      <div className="gf-row">
        <button type="button" className="btn btn-primary" disabled={saving} onClick={() => void save()}>
          Save payroll run
        </button>
      </div>
    </>
  );
}
