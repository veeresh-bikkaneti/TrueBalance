// Loads every screen at five widths and fails on page overflow, overlapping controls, targets under 44px, or text under 14px.
// Needs the app running with the books from layout-seed.mjs: a screen that cannot load its data fails.
import './harness-guard.mjs';
import { spawn, spawnSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import path from 'node:path';

const base = process.env.LAYOUT_BASE_URL ?? 'http://localhost:5173';
const widths = [1440, 1024, 768, 480, 390];
// X1: the screens a person reads all day must also fit at Windows display scaling.
const zoomScreens = ['home', 'ledger', 'papers-skipped', 'sort', 'reports', 'card-payout', 'loan-payment', 'customer-money'];
const sizes = [800, 1024, 1280, 1366, 1440, 1920].flatMap((width) => [1, 1.25, 1.5].map((zoom) => ({ width, zoom })));
// Only zoomScreens run these, so the phone and 1008 checks stay as they were.
const zoomOnlySizes = [390, 1008].flatMap((width) => [1, 1.25, 1.5].map((zoom) => ({ width, zoom })));
const screens = [
  { id: 'home', hash: '#/' },
  { id: 'ledger', hash: '#/ledger' },
  { id: 'ledger-register', hash: '#/ledger', click: 'Register' },
  { id: 'ledger-journal', hash: '#/ledger', click: 'Journal entry' },
  { id: 'reconcile', hash: '#/reconcile', date: '2026-03-31', shows: 'Sample vendor lunch' },
  { id: 'expenses', hash: '#/expenses', shows: 'office supply' },
  { id: 'expenses-edit', hash: '#/expenses', click: 'Edit Sample office supply shop with a long name', shows: 'Save changes' },
  { id: 'expenses-delete', hash: '#/expenses', click: 'Delete Sample office supply shop with a long name', shows: 'Delete expense?' },
  { id: 'recurring', hash: '#/recurring' },
  { id: 'tax-payments', hash: '#/estimated-tax', shows: 'Estimated payment' },
  { id: 'tax-payments-add', hash: '#/estimated-tax', click: 'Add payment', shows: 'Save payment' },
  { id: 'sales-tax', hash: '#/sales-tax', shows: 'Period it covers' },
  { id: 'card-payout', hash: '#/card-payout', shows: 'Split a card payout' },
  { id: 'loan-payment', hash: '#/loan-payment', shows: 'Record a loan or card payment' },
  { id: 'customer-money', hash: '#/customer-money', shows: 'Bounced payments, refunds, chargebacks and deposits' },
  { id: 'mileage', hash: '#/mileage' },
  { id: 'papers', hash: '#/papers', shows: 'still-waiting' },
  { id: 'papers-skipped', hash: '#/papers', click: 'Open sample-statement-with-skipped-lines.csv', then: 'Use this template', shows: 'above the header' },
  { id: 'sort', hash: '#/imports', click: 'Open CSV batch', shows: 'statement line' },
  { id: 'reports', hash: '#/reports' },
  { id: 'reports-cash-flow', hash: '#/reports', click: 'Cash flow' },
  { id: 'reports-schedule-c', hash: '#/reports', click: 'Schedule C map' },
  { id: 'close-year', hash: '#/reports', click: 'Close the year' },
  { id: 'setup', hash: '#/setup' },
  { id: 'settings', hash: '#/settings' },
  { id: 'settings-purge', hash: '#/settings', click: 'Purge' },
  { id: 'vault', hash: '#/vault' },
  { id: 'vendors', hash: '#/vendors' },
  { id: 'templates', hash: '#/templates', shows: 'Sample statement layout' },
];

// Node 20, which CI uses, only exposes WebSocket behind this flag. Node 22 and newer have it already.
if (typeof WebSocket === 'undefined') {
  if (process.env.LAYOUT_WS_RELAUNCH === '1') {
    console.error('FAILED: this Node has no WebSocket. Node 22 or newer has it built in.');
    process.exit(1);
  }
  const relaunch = spawnSync(
    process.execPath,
    ['--experimental-websocket', process.argv[1]],
    { stdio: 'inherit', env: { ...process.env, LAYOUT_WS_RELAUNCH: '1' } },
  );
  process.exit(relaunch.status ?? 1);
}

function which(name) {
  const finder = process.platform === 'win32' ? 'where' : 'which';
  const found = spawnSync(finder, [name], { encoding: 'utf8' });
  if (found.status !== 0) return null;
  const line = found.stdout.split(/\r?\n/).map((item) => item.trim()).find(Boolean);
  return line && existsSync(line) ? line : null;
}

const browser = [
  process.env.LAYOUT_BROWSER,
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
].find((item) => item && existsSync(item))
  ?? ['msedge', 'chromium', 'chromium-browser', 'google-chrome', 'google-chrome-stable'].map(which).find(Boolean);

if (!browser) {
  console.error('FAILED: no Edge or Chromium browser found. Set LAYOUT_BROWSER to the executable.');
  process.exit(1);
}

const port = 9333;
const child = spawn(browser, [
  '--headless=new',
  `--remote-debugging-port=${port}`,
  `--user-data-dir=${path.resolve(process.cwd(), '..', '.layout-edge')}`,
  '--disable-gpu',
  '--no-sandbox',
  '--disable-dev-shm-usage',
  'about:blank',
], { stdio: 'ignore' });

async function waitJson() {
  for (let i = 0; i < 40; i++) {
    try {
      const res = await fetch(`http://127.0.0.1:${port}/json/version`);
      if (res.ok) return;
    } catch { /* starting */ }
    await new Promise((r) => setTimeout(r, 250));
  }
  throw new Error('Edge did not open a debug port');
}

await waitJson();
const created = await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: 'PUT' });
const page = await created.json();
const ws = new WebSocket(page.webSocketDebuggerUrl);
await new Promise((resolve, reject) => {
  ws.addEventListener('open', resolve);
  ws.addEventListener('error', reject);
});

let seq = 0;
const pending = new Map();
ws.addEventListener('message', (event) => {
  const msg = JSON.parse(event.data);
  if (msg.id && pending.has(msg.id)) {
    const hold = pending.get(msg.id);
    pending.delete(msg.id);
    if (msg.error) hold.reject(new Error(JSON.stringify(msg.error)));
    else hold.resolve(msg.result);
  }
});
// Edge now and then never answers a command. Without a limit the whole check waits forever.
async function send(method, params = {}) {
  for (let attempt = 1; ; attempt++) {
    let timer;
    const late = new Promise((resolve) => { timer = setTimeout(resolve, 20000, 'late'); });
    const answer = await Promise.race([sendOnce(method, params), late]);
    clearTimeout(timer);
    if (answer !== 'late') return answer;
    const what = `${method} ${JSON.stringify(params).slice(0, 200)}`;
    if (attempt === 3) throw new Error(`Edge did not answer after 3 tries: ${what}`);
    console.log(`no answer from Edge, trying again: ${what}`);
  }
}
// A leftover Edge holds the port and the shell's output open.
process.on('exit', () => child.kill());
const sendOnce = (method, params = {}) => new Promise((resolve, reject) => {
  const id = ++seq;
  pending.set(id, { resolve, reject });
  ws.send(JSON.stringify({ id, method, params }));
});

await send('Page.enable');
await send('Runtime.enable');

const expr = `(() => {
  const root = document.documentElement;
  const selector = 'button, a, input, select, textarea, summary, [role="tab"], [role="button"]';
  const visible = (el) => {
    const box = el.getBoundingClientRect();
    if (box.width < 1 || box.height < 1) return false;
    const style = getComputedStyle(el);
    return style.visibility !== 'hidden' && style.display !== 'none';
  };
  const nodes = [...document.querySelectorAll(selector)].filter((el) => {
    if (!visible(el)) return false;
    const closed = el.closest('details:not([open])');
    return !(closed && !closed.querySelector('summary')?.contains(el) && el.tagName !== 'SUMMARY');
  });
  const boxes = nodes.map((el) => ({ el, box: el.getBoundingClientRect(), text: (el.innerText || el.getAttribute('aria-label') || el.tagName).trim().slice(0, 40) }));
  const overlaps = [];
  for (let i = 0; i < boxes.length && overlaps.length < 8; i++) {
    for (let j = i + 1; j < boxes.length && overlaps.length < 8; j++) {
      const A = boxes[i], B = boxes[j];
      if (A.el.contains(B.el) || B.el.contains(A.el)) continue;
      const x = Math.max(0, Math.min(A.box.right, B.box.right) - Math.max(A.box.left, B.box.left));
      const y = Math.max(0, Math.min(A.box.bottom, B.box.bottom) - Math.max(A.box.top, B.box.top));
      if (x * y < 8) continue;
      // Page content scrolling under the sticky top bar is normal. The side menu under it is not.
      if (!A.el.closest('.titlebar') !== !B.el.closest('.titlebar') && (A.el.closest('main') || B.el.closest('main'))) continue;
      overlaps.push(A.text + ' | ' + B.text);
    }
  }
  const small = [];
  for (const item of boxes) {
    const type = (item.el.getAttribute('type') || '').toLowerCase();
    if ((type === 'checkbox' || type === 'radio') && item.el.closest('label')) {
      const label = item.el.closest('label').getBoundingClientRect();
      if (label.width >= 44 && label.height >= 44) continue;
    }
    if (item.box.width < 44 || item.box.height < 44) small.push(item.text + ' ' + Math.round(item.box.width) + 'x' + Math.round(item.box.height));
    if (small.length >= 6) break;
  }
  const tiny = [];
  document.querySelectorAll('body *').forEach((el) => {
    if (tiny.length >= 6) return;
    if (el.closest('.vh, .vendor-sr')) return;
    const closed = el.closest('details:not([open])');
    if (closed && closed.querySelector('summary') !== el) return;
    if (![...el.childNodes].some((node) => node.nodeType === 3 && node.textContent.trim())) return;
    if (!visible(el)) return;
    const size = parseFloat(getComputedStyle(el).fontSize);
    if (size < 14) tiny.push((el.innerText || '').trim().slice(0, 30) + ' ' + size.toFixed(1) + 'px');
  });
  const clipped = [];
  const main = document.querySelector('main');
  if (main) {
    const edge = main.getBoundingClientRect().right + 1;
    for (const el of main.querySelectorAll('*')) {
      if (clipped.length >= 3) break;
      if (!visible(el) || el.closest('.vh, .vendor-sr') || el.getBoundingClientRect().right <= edge) continue;
      let box = el.parentElement;
      while (box && box !== main && !['auto', 'scroll', 'hidden'].includes(getComputedStyle(box).overflowX)) box = box.parentElement;
      if (box === main) clipped.push((el.textContent || el.tagName).trim().slice(0, 40));
    }
  }
  const header = document.querySelector('header')?.getBoundingClientRect().height ?? 0;
  return {
    clipped,
    header,
    failedLoad: document.body.innerText.includes('Request failed'),
    h1: document.querySelector('h1')?.textContent?.trim() ?? '',
    pageOverflow: root.scrollWidth > root.clientWidth + 1,
    scrollWidth: root.scrollWidth,
    clientWidth: root.clientWidth,
    overlaps,
    small,
    tiny,
  };
})()`;

// Poll the page until the expression is true. A fixed wait is too short on a slow machine.
async function until(expression, ms = 15000) {
  for (const end = Date.now() + ms; ;) {
    const result = await send('Runtime.evaluate', { expression, returnByValue: true });
    if (result.result?.value) return true;
    if (Date.now() > end) return false;
    await new Promise((r) => setTimeout(r, 200));
  }
}

const failures = [];
for (const screen of screens) {
  const runs = widths.map((width) => ({ width, zoom: 1 }));
  runs.push(...sizes.filter((s) => s.zoom !== 1 || !widths.includes(s.width)));
  if (zoomScreens.includes(screen.id)) runs.push(...zoomOnlySizes.filter((s) => s.zoom !== 1 || !widths.includes(s.width)));
  for (const scheme of ['light', 'dark']) for (const { width: windowWidth, zoom } of runs) {
    // Zoom shrinks the CSS viewport: a 1280 window at 150% lays out as 853.
    const width = Math.round(windowWidth / zoom);
    const at = (zoom === 1 ? `${width}` : `${windowWidth}@${zoom}`) + ` ${scheme}`;
    await send('Emulation.setDeviceMetricsOverride', { width, height: Math.round(900 / zoom), deviceScaleFactor: zoom, mobile: width < 768 });
    await send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: scheme }] });
    // A hash move to the same address does not reload, so an opened paper would stay open.
    await send('Page.navigate', { url: 'about:blank' });
    await send('Page.navigate', { url: `${base}/${screen.hash}` });
    await until('!!document.querySelector("h1")');
    if (screen.click) {
      const clicked = await until(`(() => { const b = [...document.querySelectorAll('button')].find((el) => (el.getAttribute('aria-label') ?? el.textContent.trim()) === ${JSON.stringify(screen.click)}); if (b) b.click(); return !!b; })()`);
      if (!clicked) failures.push(`${screen.id} ${at}: no "${screen.click}" button`);
    }
    if (screen.then) {
      await until(`(() => { const b = [...document.querySelectorAll('button')].find((el) => el.textContent.trim() === ${JSON.stringify(screen.then)} && !el.disabled); if (b) b.click(); return !!b; })()`);
    }
    if (screen.date) {
      await until(`!!document.querySelector('main input[type="date"]') && !document.querySelector('main').innerText.includes('Loading')`);
      await send('Runtime.evaluate', {
        expression: `(() => { const el = document.querySelector('main input[type="date"]'); if (!el) return;
          Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(el, ${JSON.stringify(screen.date)});
          el.dispatchEvent(new Event('input', { bubbles: true })); })()`,
      });
    }
    if (screen.shows) await until(`(document.querySelector('main')?.innerText ?? '').toLowerCase().includes(${JSON.stringify(screen.shows.toLowerCase())})`);
    await new Promise((r) => setTimeout(r, 900)); // the rest of the screen's data
    const evaled = await send('Runtime.evaluate', { expression: expr, returnByValue: true });
    const value = evaled.result?.value;
    if (!value) {
      failures.push(`${screen.id} ${at}: no measurement`);
      continue;
    }
    const bits = [];
    if ((value.h1 || '').includes('ERR_') || (value.tiny || []).some((line) => line.includes('ERR_'))) {
      console.error('FAILED: the app is not open at ' + base);
      ws.close();
      child.kill();
      process.exit(1);
    }
    if (!value.h1) bits.push('no heading');
    if (screen.shows) {
      const seen = await send('Runtime.evaluate', { expression: `document.querySelector('main')?.innerText ?? ''`, returnByValue: true });
      if (!(seen.result?.value ?? '').toLowerCase().includes(screen.shows.toLowerCase())) bits.push(`no seeded row "${screen.shows}"`);
    }
    if (value.failedLoad) bits.push('data did not load');
    if (value.clipped.length) bits.push(`clipped ${value.clipped[0]}`);
    if (zoom === 1 && width < 768 && value.header > 120) bits.push(`header ${Math.round(value.header)}px tall`);
    if (value.pageOverflow) bits.push(`overflow ${value.scrollWidth}>${value.clientWidth}`);
    if (value.overlaps.length) bits.push(`overlap ${value.overlaps[0]}`);
    if (value.small.length) bits.push(`small ${value.small[0]}`);
    if (value.tiny.length) bits.push(`text ${value.tiny[0]}`);
    if (bits.length) failures.push(`${screen.id} ${at}: ${bits.join('; ')}`);
  }
}

// The open menu must offer a way out that is on screen and tappable.
for (const width of widths.filter((w) => w <= 860)) {
  await send('Emulation.setDeviceMetricsOverride', { width, height: 600, deviceScaleFactor: 1, mobile: width < 768 });
  await send('Page.navigate', { url: `${base}/#/` });
  await until(`!!document.querySelector('.menu-btn')`);
  const out = await send('Runtime.evaluate', {
    awaitPromise: true,
    returnByValue: true,
    expression: `(async () => {
      const wait = () => new Promise((r) => setTimeout(r, 200));
      document.querySelector('.menu-btn').click(); await wait();
      const close = document.querySelector('.menu-close');
      if (!close) return 'no close button';
      const b = close.getBoundingClientRect();
      if (b.height < 44 || b.width < 44) return 'close button under 44px';
      if (!close.contains(document.elementFromPoint(b.x + b.width / 2, b.y + b.height / 2))) return 'close button is covered';
      close.click(); await wait();
      return document.querySelector('.menu.open') ? 'menu stayed open' : 'ok';
    })()`,
  });
  if (out.result?.value !== 'ok') failures.push(`menu ${width}: ${out.result?.value}`);
}

ws.close();
child.kill();
if (failures.length) {
  console.log(failures.join('\n'));
  console.error(`FAILED: ${failures.length} layout checks`);
  process.exit(1);
}
console.log('layout check passed');
