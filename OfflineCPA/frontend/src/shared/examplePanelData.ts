/*
 * Sample data for the assisted example panel. Synthetic values only, copied from section B of
 * docs/mockups/w18-review.html. Box ids are the mockup's. Field ids are the app's DOM ids.
 */

export interface ExamplePaperCell {
  text: string;
  /** Set on a cell that a field reads from (the bank column headers). */
  id?: string;
}

export interface ExamplePaperRow {
  /** Set on a row that a field reads from as a whole (a payroll box). */
  id?: string;
  cells: ExamplePaperCell[];
  header?: boolean;
}

export interface ExampleField {
  label: string;
  value: string;
}

export interface ExampleSpec {
  id: string;
  title: string;
  intro?: string;
  paperLabel?: string;
  /** Left column. Absent when the paper has no box to light (the journal entry). */
  paper?: ExamplePaperRow[];
  fields: ExampleField[];
  table?: { head: string[]; rows: string[][] };
  footnote?: string;
  /** App field DOM id -> box id on the sample paper. A field missing here lights nothing. */
  fieldBoxes: ReadonlyMap<string, string>;
}

export const PAYROLL_EXAMPLE: ExampleSpec = {
  id: 'payroll',
  title: 'Example: one payroll report',
  intro:
    'Your payroll report for one pay date, synthetic numbers. The wage lines are lettered the way your payroll screen names them (W-2 boxes 1, 3 and 5). Federal taxable pay is lower here because of a pre-tax retirement deduction.',
  paperLabel: 'Sample payroll report, synthetic',
  paper: [
    { id: 'w2-gross', cells: [{ text: 'Gross pay' }, { text: '4,000.00' }] },
    { id: 'w2-b1', cells: [{ text: 'Federal taxable wages (box 1)' }, { text: '3,800.00' }] },
    { id: 'w2-b3', cells: [{ text: 'Social Security wages (box 3)' }, { text: '4,000.00' }] },
    { id: 'w2-b5', cells: [{ text: 'Medicare wages (box 5)' }, { text: '4,000.00' }] },
    { id: 'w2-tax', cells: [{ text: 'Taxes withheld (not typed into these three fields)' }, { text: '726.00' }] },
  ],
  fields: [
    { label: 'Tax year', value: '2026' },
    { label: 'Box 1 wages ($, blank = gross)', value: '3,800.00' },
    { label: 'Box 3 wages ($, blank = gross)', value: '4,000.00' },
    { label: 'Box 5 wages ($, blank = gross)', value: '4,000.00' },
  ],
  footnote:
    'These are the three wage fields on the payroll run form. Type the amounts for this pay date only, not the year. There is no W-2 entry screen in the app today.',
  fieldBoxes: new Map([
    ['run-box1', 'w2-b1'],
    ['run-box3', 'w2-b3'],
    ['run-box5', 'w2-b5'],
  ]),
};

export const BANK_EXAMPLE: ExampleSpec = {
  id: 'bank',
  title: 'Example: a bank statement',
  paperLabel: 'Sample bank statement, synthetic',
  paper: [
    { id: 'bk-head', cells: [{ text: 'Sample bank statement, account ending 0000' }, { text: 'Example Bank' }] },
    {
      header: true,
      cells: [
        { text: 'Date', id: 'bk-date' },
        { text: 'Description', id: 'bk-desc' },
        { text: 'Amount', id: 'bk-amt' },
      ],
    },
    { cells: [{ text: '2026-11-03' }, { text: 'Sample Vendor A' }, { text: '-120.00' }] },
    { cells: [{ text: '2026-11-05' }, { text: 'Sample Client B' }, { text: '850.00' }] },
  ],
  fields: [
    { label: 'Bank name', value: 'Example Bank' },
    { label: 'Date column', value: 'Date' },
    { label: 'Description column', value: 'Description' },
    { label: 'Amount column', value: 'Amount' },
    { label: 'Money out shows as', value: 'A minus sign' },
  ],
  fieldBoxes: new Map([
    ['bank-name', 'bk-head'],
    ['col-date', 'bk-date'],
    ['col-description', 'bk-desc'],
    ['col-amount', 'bk-amt'],
  ]),
};

export const JOURNAL_EXAMPLE: ExampleSpec = {
  id: 'journal',
  title: 'Example: a bank fee entry',
  intro: 'No paper for this one. You type the entry from the plan. Filled in here for the example only.',
  fields: [
    { label: 'Entry memo', value: 'Sample: bank service charge for the month' },
    { label: 'Memo (line 1)', value: 'Sample bank fee' },
    { label: 'Memo (line 2)', value: 'Sample bank fee, offset' },
  ],
  table: {
    head: ['Account', 'Debit', 'Credit'],
    rows: [
      ['Bank fees', '25.00', ''],
      ['Checking', '', '25.00'],
    ],
  },
  footnote:
    'Line 1 is money spent, so it goes in Debit. Line 2 is the money leaving your bank, so it goes in Credit. Debits 25.00 and credits 25.00, so the entry balances. Headers match the ledger screen.',
  fieldBoxes: new Map(),
};
