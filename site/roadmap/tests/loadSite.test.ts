import { describe, expect, it } from 'vitest';
import {

  fetchText,
  releasesFromGithub,
  type Io,
} from '../src/data/loadSite';
import { evidencePrs } from '../src/data/parseBacklog';

const TTL_MS = 15 * 60 * 1000;

type Reply = (init?: RequestInit) => Response | Promise<Response>;

/** A stand-in for the outside world: each fetch pops the next scripted reply, or throws when none is left. */
const makeIo = (replies: Reply[] = [], start = 100_000): { io: Io; calls: string[] } => {
  const store = new Map<string, string>();
  const calls: string[] = [];
  const impl: Io = {
    fetch: async (_url, init) => {
      calls.push(`${String(_url)}|${init?.headers ? JSON.stringify(init.headers) : ''}`);
      const reply = replies.shift();
      if (!reply) throw new Error('no reply scripted');
      return reply(init);
    },
    storage: {
      get: (key) => store.get(key) ?? null,
      set: (key, value) => void store.set(key, value),
      remove: (key) => void store.delete(key),
    },
    now: () => start,
  };
  return { io: impl, calls };
};

describe('fetchText, the one cached read every page shares', () => {
  it('serves a fresh cache entry without touching the network', async () => {
    const { io, calls } = makeIo();
    io.storage.set('tb.k', JSON.stringify({ at: 0, body: 'cached text' }));
    const result = await fetchText('https://example.test/x', 'tb.k', io);
    expect(result.body).toBe('cached text');
    expect(result.source.kind).toBe('cache');
    expect(calls).toEqual([]);
  });

  it('stores an ETag and sends it back on the next read', async () => {
    const { io, calls } = makeIo([
      () => new Response('first body', { status: 200, headers: { ETag: '"abc"' } }),
      () => new Response(null, { status: 304 }),
    ]);
    const first = await fetchText('https://example.test/x', 'tb.k', io);
    expect(first.body).toBe('first body');
    expect(first.source.kind).toBe('github');
    // Past the TTL the cache revalidates instead of trusting the stored body.
    io.now = () => 100_000 + TTL_MS + 1;
    const second = await fetchText('https://example.test/x', 'tb.k', io);
    expect(second.body).toBe('first body');
    expect(second.source.kind).toBe('cache');
    expect(calls[1]).toContain('If-None-Match');
  });

  it('falls back to the stale entry when GitHub refuses', async () => {
    const { io } = makeIo([() => new Response(null, { status: 403 })]);
    io.storage.set('tb.k', JSON.stringify({ at: 0, body: 'stale but real' }));
    io.now = () => 999_999_999;
    const result = await fetchText('https://example.test/x', 'tb.k', io);
    expect(result.body).toBe('stale but real');
    expect(result.source.kind).toBe('cache');
    expect(result.source.stale).toBe(true);
  });

  it('returns nothing rather than inventing data when there is no fallback', async () => {
    const { io } = makeIo([() => new Response(null, { status: 403 })]);
    const result = await fetchText('https://example.test/x', 'tb.none', io);
    expect(result.body).toBeNull();
    expect(result.source.kind).toBe('bundled');
  });

  it('treats a network outage like a refusal', async () => {
    const { io } = makeIo([
      () => {
        throw new Error('offline');
      },
    ]);
    const result = await fetchText('https://example.test/x', 'tb.none', io);
    expect(result.body).toBeNull();
  });

  it('reads the rate-limit headers, then stops asking until the reset', async () => {
    const reset = 1_800_000_000; // whole seconds since the epoch, as GitHub sends it
    const budget = (left: number) => ({ 'x-ratelimit-remaining': String(left), 'x-ratelimit-reset': String(reset) });
    const { io, calls } = makeIo([
      () => new Response('first body', { status: 200, headers: budget(0) }),
      () => new Response('second body', { status: 200, headers: budget(59) }),
      () => new Response('third body', { status: 200, headers: budget(58) }),
    ]);
    io.now = () => 1_000_000;
    expect((await fetchText('https://example.test/x', 'tb.a', io)).body).toBe('first body');

    // Nothing left in the budget: the next read serves the copy on hand and touches no network.
    const held = await fetchText('https://example.test/y', 'tb.b', io);
    expect(calls).toHaveLength(1);
    expect(held.body).toBeNull();
    expect(held.source.kind).toBe('bundled');

    // Past the reset it asks again, and a budget back above zero opens the gate for good.
    io.now = () => (reset + 1) * 1000;
    expect((await fetchText('https://example.test/x', 'tb.a', io)).body).toBe('second body');
    expect((await fetchText('https://example.test/z', 'tb.c', io)).body).toBe('third body');
    expect(calls).toHaveLength(3);
  });

  it('leaves the gate open when the response carries no rate-limit headers', async () => {
    const { io, calls } = makeIo([
      () => new Response('one', { status: 200 }),
      () => new Response('two', { status: 200 }),
    ]);
    io.now = () => 1_000_000;
    expect((await fetchText('https://example.test/a', 'tb.a', io)).body).toBe('one');
    // raw.githubusercontent.com sends no budget headers, so a missing one must not read as zero.
    expect((await fetchText('https://example.test/b', 'tb.b', io)).body).toBe('two');
    expect(calls).toHaveLength(2);
  });
});

describe('the GitHub shapes', () => {
  it('maps release tags to versions with dates, ignoring drafts without one', () => {
    const { releases, fromGithub } = releasesFromGithub(
      [
        { tag_name: 'v1.0.1', published_at: '2026-12-21T12:00:00Z' },
        { tag_name: 'v1.0.0', published_at: '2026-12-20T12:00:00Z' },
        { tag_name: 'nightly', published_at: '2026-12-22T12:00:00Z' },
      ],
      [],
    );
    expect(fromGithub).toBe(true);
    expect(releases).toEqual([
      { version: '1.0.1', date: '2026-12-21' },
      { version: '1.0.0', date: '2026-12-20' },
    ]);
  });

  it('falls back to the bundled changelog when the endpoint answers nothing usable', () => {
    const { releases, fromGithub } = releasesFromGithub(null, [{ version: '1.0.0', date: '2026-12-20' }]);
    expect(fromGithub).toBe(false);
    expect(releases).toEqual([{ version: '1.0.0', date: '2026-12-20' }]);
  });

  it('reads every PR number the evidence column names', () => {
    expect(evidencePrs('shipped on feat/x (PR 174); follow-up #171 and PR 174 again')).toEqual([174, 171]);
    expect(evidencePrs('no pull request here')).toEqual([]);
  });
});
