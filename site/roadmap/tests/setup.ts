// Node 25+ ships its own `localStorage` global, undefined without a flag, and it hides jsdom's.
// CI's Node 20 has no such global, which is why these tests only failed on newer local machines.
declare const jsdom: { window: Window } | undefined;

for (const name of ['localStorage', 'sessionStorage'] as const) {
  if (typeof jsdom !== 'undefined' && !globalThis[name]) {
    Object.defineProperty(globalThis, name, { value: jsdom.window[name], configurable: true });
  }
}
