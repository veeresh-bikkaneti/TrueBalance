/** Display helpers for the ledger screen. Dates on screen are never ISO. */

export const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'] as const;

const FULL_MONTHS = ['january', 'february', 'march', 'april', 'may', 'june', 'july', 'august', 'september', 'october', 'november', 'december'];

/** Codes the charts treat as accounts that stay. There is no flag on the account API. */
export const BUILT_IN_CODES = new Set(['1000', '1010', '3000', '3100', '3200']);

export interface ChartAccount {
  accountId: string;
  code: string;
  name: string;
  type: string;
  isActive: boolean;
}

export interface BalanceRow {
  accountId: string;
  code: string;
  name: string;
  balance: number;
}

export interface RegisterRow {
  date: string;
  reference: string | null;
  memo: string;
  debit: number | null;
  credit: number | null;
  balance: number;
  entryId: string;
  reversesEntryId: string | null;
  /** TD-080: when the entry was posted; null reads as "before tracking". */
  postedAtUtc: string | null;
}

export interface AccountRegister {
  accountId: string;
  openingBalance: number;
  rows: RegisterRow[];
}

export interface JournalLine {
  key: string;
  accountId: string;
  debit: string;
  credit: string;
  memo: string;
}

export type TemplateId = 'blank' | 'payroll' | 'owner' | 'depreciation';

export interface TemplateLine {
  code: string;
  debit: string;
  credit: string;
  memo: string;
}

/** Payroll is the same entry on both business charts. Only the two expense codes differ. */
const payroll = (wages: string, employerTax: string): TemplateLine[] => [
  { code: wages, debit: '1200.00', credit: '', memo: 'Gross wages' },
  { code: '2210', debit: '', credit: '90.00', memo: 'Federal withholding' },
  { code: '2220', debit: '', credit: '36.00', memo: 'State withholding' },
  { code: '2230', debit: '', credit: '74.40', memo: 'Social security withholding' },
  { code: '2240', debit: '', credit: '17.40', memo: 'Medicare withholding' },
  { code: '1000', debit: '', credit: '982.20', memo: 'Net pay' },
  { code: employerTax, debit: '74.40', credit: '', memo: 'Employer social security' },
  { code: '2230', debit: '', credit: '74.40', memo: 'Employer social security' },
  { code: employerTax, debit: '17.40', credit: '', memo: 'Employer Medicare' },
  { code: '2240', debit: '', credit: '17.40', memo: 'Employer Medicare' },
  { code: employerTax, debit: '12.00', credit: '', memo: 'Employer unemployment' },
  { code: '2250', debit: '', credit: '12.00', memo: 'Employer unemployment' },
];

export const TEMPLATE_NAMES: Record<Exclude<TemplateId, 'blank'>, string> = {
  payroll: 'Payroll',
  owner: 'Owner contribution',
  depreciation: 'Depreciation',
};

/**
 * Sample figures from the ledger mockup, keyed by template and then by chart.
 * A chart that lacks a right account for a template does not list it, so the screen hides the button.
 */
export const TEMPLATES: Record<Exclude<TemplateId, 'blank'>, Partial<Record<string, TemplateLine[]>>> = {
  payroll: {
    'sole-proprietor': payroll('6410', '6430'),
    's-corporation': payroll('5200', '5630'),
  },
  owner: {
    'sole-proprietor': [
      { code: '1000', debit: '500.00', credit: '', memo: 'Owner contribution' },
      { code: '3300', debit: '', credit: '500.00', memo: 'Owner contribution' },
    ],
    's-corporation': [
      { code: '1000', debit: '500.00', credit: '', memo: 'Owner contribution' },
      { code: '3000', debit: '', credit: '500.00', memo: 'Owner contribution' },
    ],
  },
  depreciation: {
    'sole-proprietor': [
      { code: '5400', debit: '40.00', credit: '', memo: 'Monthly depreciation' },
      { code: '1510', debit: '', credit: '40.00', memo: 'Monthly depreciation' },
    ],
    's-corporation': [
      { code: '5800', debit: '40.00', credit: '', memo: 'Monthly depreciation' },
      { code: '1510', debit: '', credit: '40.00', memo: 'Monthly depreciation' },
    ],
  },
};

/** The words a person reads for each account type the wire sends. */
const TYPE_LABELS: Record<string, string> = {
  asset: 'Asset',
  liability: 'Liability',
  equity: 'Equity',
  revenue: 'Income',
  expense: 'Expense',
};

export function typeLabel(type: string): string {
  return TYPE_LABELS[type] ?? type;
}

/** Credit-normal types show a positive number when the signed balance is a credit. */
export function displayBalance(type: string, signed: number): number {
  if (type === 'liability' || type === 'equity' || type === 'revenue') return -signed;
  return signed;
}

export function money(value: number): string {
  const cents = Math.round(value * 100);
  const negative = cents < 0;
  const abs = Math.abs(cents);
  const dollars = Math.floor(abs / 100).toLocaleString('en-US');
  const frac = String(abs % 100).padStart(2, '0');
  const body = `$${dollars}.${frac}`;
  return negative ? `\u2212${body}` : body;
}

/** A date inside the book year drops the year. Any other year keeps it. */
export function formatBookDate(iso: string, bookYear: number | null): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso);
  if (!match) return iso;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const label = `${MONTHS[month - 1] ?? match[2]} ${day}`;
  if (bookYear !== null && year === bookYear) return label;
  return `${label}, ${year}`;
}

/** Text the person typed. Returns ISO for the API, or null when it is not a real date. */
export function parseBookDate(text: string, bookYear: number | null): string | null {
  const trimmed = text.trim();
  const iso = /^(\d{4})-(\d{2})-(\d{2})$/.exec(trimmed);
  if (iso) {
    const year = Number(iso[1]);
    const month = Number(iso[2]) - 1;
    const day = Number(iso[3]);
    const check = new Date(Date.UTC(year, month, day));
    if (check.getUTCFullYear() !== year || check.getUTCMonth() !== month || check.getUTCDate() !== day) return null;
    return trimmed;
  }
  const match = /^([A-Za-z]+)\s+(\d{1,2})(?:,?\s*(\d{4}))?$/.exec(trimmed);
  if (!match) return null;
  const monthName = match[1].toLowerCase();
  const month = FULL_MONTHS.findIndex((name) => name.startsWith(monthName) && monthName.length >= 3);
  if (month < 0) return null;
  const year = match[3] ? Number(match[3]) : bookYear;
  const day = Number(match[2]);
  if (!year || day < 1) return null;
  const check = new Date(Date.UTC(year, month, day));
  if (check.getUTCFullYear() !== year || check.getUTCMonth() !== month || check.getUTCDate() !== day) return null;
  const mm = String(month + 1).padStart(2, '0');
  const dd = String(day).padStart(2, '0');
  return `${year}-${mm}-${dd}`;
}

export function parseMoney(text: string): number | null {
  const trimmed = text.trim();
  if (!trimmed) return null;
  const cleaned = trimmed.replace(/[$,]/g, '').replace(/^\u2212/, '-');
  if (!/^-?\d+(\.\d{1,2})?$/.test(cleaned)) return null;
  return Math.round(Number(cleaned) * 100) / 100;
}

export function round2(value: number): number {
  return Math.round(value * 100) / 100;
}

/** Opening entry is the day before January 1 of the book year. */
export function openingEntryIso(bookYear: number): string {
  return `${bookYear - 1}-12-31`;
}

export function equityCodeFor(kind: string | null): string | null {
  const chart = (kind ?? '').trim().toLowerCase();
  if (chart === 'household' || chart === 'sole-proprietor') return '3000';
  if (chart === 's-corporation') return '3100';
  return null;
}

/** A fresh journal form: two empty lines. Unlike the named templates it carries no sample figures. */
export function blankLines(): JournalLine[] {
  return [
    { key: 'b1', accountId: '', debit: '', credit: '', memo: '' },
    { key: 'b2', accountId: '', debit: '', credit: '', memo: '' },
  ];
}

let lineKey = 0;

export function linesFromTemplate(spec: TemplateLine[], accounts: readonly ChartAccount[]): JournalLine[] {
  return spec.map((line) => {
    lineKey += 1;
    const account = accounts.find((item) => item.code === line.code);
    return {
      key: `t${lineKey}`,
      accountId: account?.accountId ?? '',
      debit: line.debit,
      credit: line.credit,
      memo: line.memo,
    };
  });
}

export interface JournalMath {
  debits: number;
  credits: number;
  difference: number;
  balanced: boolean;
  ready: boolean;
  errors: string[];
  invalidFields: string[];
}

/** Post stays off until every filled line has an account, valid non-negative amounts, and $0.00 difference. */
export function journalMath(lines: readonly JournalLine[]): JournalMath {
  let debitCents = 0;
  let creditCents = 0;
  let filled = 0;
  let ready = true;
  const errorSet = new Set<string>();
  const invalidFields: string[] = [];

  for (const line of lines) {
    const rawDebit = line.debit.trim();
    const rawCredit = line.credit.trim();
    const debit = rawDebit ? parseMoney(rawDebit) : 0;
    const credit = rawCredit ? parseMoney(rawCredit) : 0;

    if (debit === null) {
      ready = false;
      invalidFields.push(`${line.key}:debit`);
      errorSet.add('Amounts must be valid numbers with at most 2 decimal places.');
    } else if (debit < 0) {
      ready = false;
      invalidFields.push(`${line.key}:debit`);
      errorSet.add('Negative amounts are not allowed; use the Debit or Credit column instead.');
    }

    if (credit === null) {
      ready = false;
      invalidFields.push(`${line.key}:credit`);
      errorSet.add('Amounts must be valid numbers with at most 2 decimal places.');
    } else if (credit < 0) {
      ready = false;
      invalidFields.push(`${line.key}:credit`);
      errorSet.add('Negative amounts are not allowed; use the Debit or Credit column instead.');
    }

    if (debit === null || credit === null || debit < 0 || credit < 0) {
      continue;
    }

    if (debit > 0 && credit > 0) {
      ready = false;
      invalidFields.push(`${line.key}:debit`, `${line.key}:credit`);
      errorSet.add('Enter either a debit or a credit on a line, not both.');
    }
    if (debit === 0 && credit === 0) continue;
    filled += 1;
    if (!line.accountId) ready = false;
    debitCents += Math.round(debit * 100);
    creditCents += Math.round(credit * 100);
  }
  const debits = debitCents / 100;
  const credits = creditCents / 100;
  const difference = (debitCents - creditCents) / 100;
  const balanced = difference === 0 && filled >= 2;
  return {
    debits,
    credits,
    difference,
    balanced,
    ready: ready && balanced,
    errors: [...errorSet],
    invalidFields,
  };
}

export interface OpeningLine {
  accountId: string;
  amount: number;
}

/**
 * Turns the typed figures into signed postings. An asset is typed as what you have, a liability
 * as what you owe, so a minus sign flips the side: an overdrawn bank posts as a credit.
 * Text that is not a number stops the whole post. Skipping it would drop a posted figure.
 */
export function openingDraft(
  accounts: readonly ChartAccount[],
  amounts: Record<string, string>,
  equityId: string,
): { ok: boolean; unreadable: string[]; lines: OpeningLine[]; debits: number; credits: number } {
  const lines: OpeningLine[] = [];
  const unreadable: string[] = [];
  let sumCents = 0;
  for (const account of accounts) {
    if (account.accountId === equityId) continue;
    if (account.type !== 'asset' && account.type !== 'liability') continue;
    const parsed = amounts[account.accountId]?.trim() ? parseMoney(amounts[account.accountId]) : 0;
    if (parsed === null) unreadable.push(account.accountId);
    if (parsed === null || parsed === 0) continue;
    const signed = account.type === 'liability' ? -parsed : parsed;
    sumCents += Math.round(signed * 100);
    lines.push({ accountId: account.accountId, amount: signed });
  }
  const equityAmount = round2(-sumCents / 100);
  if (equityAmount !== 0) lines.push({ accountId: equityId, amount: equityAmount });
  let debitCents = 0;
  let creditCents = 0;
  for (const line of lines) {
    if (line.amount > 0) debitCents += Math.round(line.amount * 100);
    else creditCents += Math.round(-line.amount * 100);
  }
  return {
    ok: unreadable.length === 0 && lines.length > 1 && debitCents === creditCents && debitCents > 0,
    unreadable,
    lines,
    debits: debitCents / 100,
    credits: creditCents / 100,
  };
}

/** The posted opening entry, shown back the way it was typed. The equity line is worked out, not typed. */
export function openingAmountsFrom(accounts: readonly ChartAccount[], posted: readonly OpeningLine[]): Record<string, string> {
  const amounts: Record<string, string> = {};
  for (const line of posted) {
    const type = accounts.find((account) => account.accountId === line.accountId)?.type;
    if (type !== 'asset' && type !== 'liability') continue;
    amounts[line.accountId] = (type === 'liability' ? -line.amount : line.amount).toFixed(2);
  }
  return amounts;
}
