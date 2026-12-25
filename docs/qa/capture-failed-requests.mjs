// Dev-only QA kit (BG-248): logs the URL and body of every 4xx/5xx while it loops Home. Synthetic books only.
// Start the app with WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333, then:
//   node docs/qa/capture-failed-requests.mjs [visits]
const visits = Number(process.argv[2] ?? 50);
const pages = await (await fetch('http://127.0.0.1:9333/json')).json();
const ws = new WebSocket(pages.find((p) => p.type === 'page').webSocketDebuggerUrl);
await new Promise((ok) => (ws.onopen = ok));
let id = 0;
const waiting = new Map();
const requests = new Map();
const failed = [];
let total = 0;
const send = (method, params = {}) =>
  new Promise((ok) => {
    waiting.set(++id, ok);
    ws.send(JSON.stringify({ id, method, params }));
  });
ws.onmessage = ({ data }) => {
  const m = JSON.parse(data);
  if (m.id) return waiting.get(m.id)?.(m.result);
  if (m.method === 'Network.requestWillBeSent') requests.set(m.params.requestId, m.params.request);
  if (m.method === 'Network.responseReceived' && m.params.response.url.includes('/api/')) {
    total++;
    const { status, url } = m.params.response;
    const request = requests.get(m.params.requestId);
    if (status >= 400) failed.push({ status, method: request?.method, url, body: request?.postData ?? null });
  }
};
const sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
const run = (expression) => send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
await send('Network.enable');
for (let i = 0; i < visits; i++) {
  await run("location.hash = '#/settings'");
  await sleep(150);
  await run("location.hash = '#/'");
  await sleep(600);
}
const text = (await run('document.body.innerText'))?.result?.value ?? '';
console.log(JSON.stringify({ visits, apiResponses: total, failed, homeText: text.slice(0, 300) }, null, 1));
ws.close();
