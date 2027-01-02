import { describe, expect, it } from 'vitest';
import { fetchJson, PULLS_URL, type Io } from '../src/data/loadSite';

describe('the pulls call and its cache', () => {
  it('reads up to 100 pulls in one call', () => {
    expect(PULLS_URL).toContain('per_page=100');
    expect(PULLS_URL).toContain('state=all');
  });

  it('still returns the pulls when the cache write fails', async () => {
    const io: Io = {
      fetch: async () => new Response('[{"number":1}]', { status: 200, headers: { ETag: '"v1"' } }),
      storage: {
        get: () => null,
        set: () => {
          throw new Error('storage full');
        },
        remove: () => {},
      },
      now: () => Date.UTC(2026, 11, 30),
    };
    const result = await fetchJson<{ number: number }[]>(PULLS_URL, 'tb.pulls.v2', io);
    expect(result.body).toEqual([{ number: 1 }]);
    expect(result.source.kind).toBe('github');
  });
});
