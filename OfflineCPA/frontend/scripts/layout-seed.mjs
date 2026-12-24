// Synthetic books for layout-check.mjs. Run once against a fresh Development backend behind port 5173.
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
await api('POST', '/api/mileage', {
  date: '2026-03-05', purpose: 'Sample client visit across town', miles: 12.5, startOdometer: 1000, endOdometer: 1012.5,
  destination: 'Sample destination with a long name', startingPoint: 'Sample starting point', vehicle: 'Sample vehicle',
});
await api('POST', '/api/vendors', { name: 'Sample Vendor', issue1099: true, taxIdType: null, taxId: null });
console.log('seeded');
