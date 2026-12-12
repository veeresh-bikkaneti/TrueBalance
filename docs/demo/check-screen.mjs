import { readFileSync, readdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const dir = process.argv[2] || dirname(fileURLToPath(import.meta.url));
const names = readdirSync(dir).filter((name) => /^(ledger|reports)\.html$/.test(name));
if (names.length === 0) {
  console.error('No ledger.html or reports.html in ' + dir);
  process.exit(1);
}

let failed = 0;
const bad = (msg) => { failed++; console.error('FAIL ' + msg); };

for (const name of names) {
  const file = join(dir, name);
  const html = readFileSync(file, 'utf8');
  const body = html.slice(html.indexOf('</style>'), html.indexOf('<script>'));
  if (/\b20\d{2}-\d{2}-\d{2}\b/.test(body)) bad(name + ' shows an ISO date');
  if (/type="date"/.test(body)) bad(name + ' uses a date input');
  if (body.includes('data-nav="ten"') || />1099 summary<\/(button|a)>/.test(body)) bad(name + ' puts 1099 in a menu');
  if (!body.includes('>1099 summary<')) bad(name + ' is missing the Vendors 1099 tab');
  if (!body.includes('Pretend Bakery LLC · 2026 books')) bad(name + ' is not the 2026 bakery books');
  if (!body.includes('>5</span>')) bad(name + ' badge is not 5');
  if (!html.includes('M12 3v18')) bad(name + ' is missing the accounting-basis icon');
  if (!html.includes('.sheet th.num') || !html.includes('button.btn.primary:disabled')) bad(name + ' is missing the shared screen rules');
  if (name === 'ledger.html') {
    const waiting = (html.match(/id="v-sort">[\s\S]*?<tbody>([\s\S]*?)<\/tbody>/) || [])[1] || '';
    const rows = (waiting.match(/<tr>/g) || []).length;
    if (rows !== 5) bad('ledger sort rows are ' + rows + ', badge is 5');
    if (!html.includes('$8,500.00') || !html.includes('$800.00')) bad('ledger money is not in Release 2 form');
  }
  if (name === 'reports.html') {
    for (const needle of ['Calendar year 2026', '$250.00', '$860.58', '−$610.58', '$11,520.00', '$8,500.00']) {
      if (!html.includes(needle)) bad('reports missing ' + needle);
    }
  }
}

if (failed) {
  console.error(failed + ' failed');
  process.exit(1);
}
console.log('check ok: ' + names.join(', '));
