// Synthetic books for layout-check.mjs. Run once against a fresh Development backend behind port 5173.
import './harness-guard.mjs';

const base = process.env.LAYOUT_BASE_URL ?? 'http://localhost:5173';
async function api(method, url, body) {
  const res = await fetch(base + url, {
    method,
    headers: { 'content-type': 'application/json', origin: 'http://localhost:5173' },
    body: body && JSON.stringify(body),
  });
  const text = await res.text();
  if (!res.ok) throw new Error(`${method} ${url} ${res.status} ${text.slice(0, 200)}`);
  return text ? JSON.parse(text) : null;
}

await api('POST', '/api/vault/setup', { passphrase: 'synthetic layout passphrase 2026' });
await api('POST', '/api/books/setup', { kind: 'sole-proprietor', taxYear: 2026, businessName: 'Sample Books' });
const accounts = await api('GET', '/api/ledger/accounts');
const cash = accounts.find((a) => a.name === 'Operating Checking');
const expense = accounts.find((a) => a.type === 'expense');
const entry = await api('POST', '/api/ledger/entries', {
  date: '2026-03-05',
  memo: 'Sample vendor lunch with a fairly long memo line',
  periodId: '00000000-0000-0000-0000-000000000000',
  lines: [{ accountId: expense.accountId, amount: 1234567.89 }, { accountId: cash.accountId, amount: -1234567.89 }],
});
await api('POST', `/api/ledger/entries/${entry.id}/post`);
const salesTax = accounts.find((a) => a.code === '2260');
const collected = await api('POST', '/api/ledger/entries', {
  date: '2026-03-06',
  memo: 'Sample sales tax collected',
  periodId: '00000000-0000-0000-0000-000000000000',
  lines: [{ accountId: cash.accountId, amount: 100 }, { accountId: salesTax.accountId, amount: -100 }],
});
await api('POST', `/api/ledger/entries/${collected.id}/post`);
await api('POST', '/api/mileage', {
  date: '2026-03-05', purpose: 'Sample client visit across town', miles: 12.5, startOdometer: 1000, endOdometer: 1012.5,
  destination: 'Sample destination with a long name', startingPoint: 'Sample starting point', vehicle: 'Sample vehicle',
});
await api('POST', '/api/vendors', { name: 'Sample Vendor', issue1099: true, taxIdType: null, taxId: null });
// Imported papers, so Expenses, Sort and post, Reconcile, Templates and the inbox have rows to lay out.
async function upload(name, csv) {
  const form = new FormData();
  form.append('files', new Blob([csv], { type: 'text/csv' }), name);
  const res = await fetch(base + '/api/papers', { method: 'POST', headers: { origin: 'http://localhost:5173' }, body: form });
  if (!res.ok) throw new Error(`upload ${name} ${res.status} ${(await res.text()).slice(0, 200)}`);
  return (await res.json()).ids[0];
}

async function importPaper(name, csv, kindId, layout, columns, add) {
  const id = await upload(name, csv);
  await api('POST', `/api/papers/${id}/kind`, { kindId });
  const fieldMap = Object.fromEntries(columns.map((field, column) => [field, { column }]));
  await api('POST', `/api/papers/${id}/template`, { templateId: null, name: layout, fieldMap, options: null });
  await api('POST', `/api/papers/${id}/add`, add);
}

await importPaper(
  'sample-expense-report-with-a-long-file-name.csv',
  'Date,Paid To,Amount,Purpose,Paid With\n03/09/2026,Sample office supply shop with a long name,12345.67,Sample office supplies for the back room,Business Card\n',
  'expense-report', 'Sample expense layout with a long name', ['date', 'paidTo', 'amount', 'purpose', 'paidWith'], {},
);
await importPaper(
  'sample-bank-statement.csv',
  'Date,Description,Amount\n03/10/2026,Sample statement line with a fairly long description,-1234.56\n03/11/2026,Sample deposit,2500.00\n',
  'statement', 'Sample statement layout with a long name', ['date', 'description', 'amount'], { bankAccountId: cash.accountId },
);
await upload('sample-paper-still-waiting-with-a-long-file-name.csv', 'Alpha,Beta,Gamma\n1,2,3\n');
// A statement with lines above its header, so the inbox shows skipped lines to add by hand.
const withPreamble = await upload(
  'sample-statement-with-skipped-lines.csv',
  'Sample account summary for the whole statement period with a long heading line\nReference REF0123456789012345678901234567890123456789012345678901234567890123456789\n03/02/2026,Sample line above the header with a long description,-10.00\nDate,Description,Amount\n03/12/2026,Sample later line,-20.00\n',
);
await api('POST', `/api/papers/${withPreamble}/kind`, { kindId: 'statement' });
// TD-038: estimated tax payments, so the screen has rows to lay out. Synthetic amounts and names only.
const confirmationPaper = await upload('sample-tax-confirmation.csv', 'Sample confirmation line\n');
const payment = (body) => api('POST', '/api/tax-payments', {
  taxYear: 2026, who: 'you', shareholderId: null, federal: true, stateName: null, type: 'estimated', quarter: 1,
  datePaid: '2026-04-10', amount: 1500, confirmation: null, paidFromAccountId: null, companyAccountId: null,
  paperId: null, entry: null, ...body,
});
await payment({ paidFromAccountId: cash.accountId, entry: { mode: 'new' }, confirmation: 'SAMPLE-0001', paperId: confirmationPaper });
await payment({ type: 'overpayment', datePaid: '2026-04-15', amount: 300 });
await payment({ quarter: 2, datePaid: '2026-06-12', federal: false, stateName: 'Example State', amount: 400 });
console.log('seeded');
