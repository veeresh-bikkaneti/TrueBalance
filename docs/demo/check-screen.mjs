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

function disabledActions(body) {
  const tags = body.match(/<button\b[^>]*>/g) || [];
  const misses = [];
  for (const tag of tags) {
    if (!/\bdisabled\b/.test(tag)) continue;
    const cls = (tag.match(/\bclass="([^"]*)"/) || [])[1] || '';
    const parts = cls.split(/\s+/);
    if (parts.includes('btn') && !parts.includes('primary')) misses.push(tag);
  }
  return misses;
}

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
  if (/Dec 31(?!, 2025)/.test(body)) bad(name + ' shows Dec 31 without the year');
  for (const tag of disabledActions(body)) bad(name + ' disabled action button lacks primary: ' + tag);
  if (name === 'ledger.html') {
    const waiting = (html.match(/id="v-sort">[\s\S]*?<tbody>([\s\S]*?)<\/tbody>/) || [])[1] || '';
    const rows = (waiting.match(/<tr>/g) || []).length;
    if (rows !== 5) bad('ledger sort rows are ' + rows + ', badge is 5');
    if (!html.includes('$8,500.00') || !html.includes('$800.00')) bad('ledger money is not in Release 2 form');
    if (!html.includes('Dec 31, 2025')) bad('ledger opening date omits 2025');
    if (!html.includes('#v-opening .cols{grid-template-columns:minmax(0,.8fr) minmax(22rem,1.4fr)}')) bad('ledger opening journal is still clipped');
    if (!html.includes('#v-opening .grid table{width:100%;table-layout:fixed}')) bad('ledger opening journal can scroll sideways');
  }
  if (name === 'reports.html') {
    for (const needle of ['Calendar year 2026', '$250.00', '$860.58', '−$610.58', '$11,520.00', '$8,500.00', 'Dec 31, 2025']) {
      if (!html.includes(needle)) bad('reports missing ' + needle);
    }
    if (!html.includes('>Lock January 2026<')) bad('reports lock button is not Lock January 2026');
    if (html.includes('Lock 2026<')) bad('reports still says Lock 2026');
    if (!html.includes('.months li,.months li span{white-space:nowrap}')) bad('reports month status can wrap');
    const close = (html.match(/id="v-close"[\s\S]*?<\/section>/) || [])[0] || '';
    if (!close.includes('January postings') || !close.includes('$2,580.58') || !close.includes('$12,380.58')) {
      bad('close panel does not name January postings and the ending trial balance');
    }
    const audit = (html.match(/id="v-audit"[\s\S]*?<\/section>/) || [])[0] || '';
    const posted = audit.match(/<tr[^>]*>[\s\S]*?JE-1006 posted[\s\S]*?<\/tr>/);
    const postAt = audit.indexOf('JE-1006 posted');
    const revAt = audit.indexOf('JE-1006R');
    if (!posted || !posted[0].includes('Jan 14') || !posted[0].includes('$35.00') || postAt < 0 || revAt < 0 || postAt > revAt) {
      bad('audit is missing the Jan 14 JE-1006 post of $35.00 before the reversal');
    }
  }
}

if (failed) {
  console.error(failed + ' failed');
  process.exit(1);
}
console.log('check ok: ' + names.join(', '));
