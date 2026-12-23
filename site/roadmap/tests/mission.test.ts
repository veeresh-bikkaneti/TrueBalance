import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { buildStops, type Mission, type Stop } from '../src/data/stops';
import { upcoming } from '../src/data/wording';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const m = mission as Mission;
const trust = read('../../../docs/trust.md');
const trustLines = trust.split(/\r?\n/);
const mockup = read('../../../docs/mockups/site-home.html');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases = parseReleases(read('../../../CHANGELOG.md'));
const stops: Stop[] = buildStops(board, m, releases, new Date('2026-12-22T00:00:00Z'));

/** Every sentence a visitor reads on the 3D sign, as one list. */
const signs = [
  m.mission.sign,
  m.audience.sign,
  m.vision.sign,
  ...m.values.map((value) => value.sign),
  ...m.worksToday.map((feature) => feature.sign),
  ...Object.values(m.releaseSigns),
  ...Object.values(m.waveSigns),
];

describe('the mission copy', () => {
  it('never says open source, and says the source is on GitHub instead', () => {
    expect(JSON.stringify(m)).not.toMatch(/open source/i);
    expect(m.vision.body).toMatch(/with its source on GitHub/);
  });

  it('uses no numbered value eyebrows', () => {
    expect(m.values.every((value) => value.eyebrow === 'What we value')).toBe(true);
  });

  it('keeps every privacy sentence to what docs/trust.md supports', () => {
    expect(trust).toContain('TrueBalance never sends your books anywhere');
    expect(m.mission.body).toContain('TrueBalance never sends your books anywhere');
    expect(m.worksToday[4].benefit).toContain('TrueBalance never sends your books anywhere');
    expect(m.worksToday[4].benefit).toContain('the Windows web component may send Microsoft its own diagnostic data');
    // Names are not masked yet (TD-067), so no sentence may say they are.
    const sentences = JSON.stringify(m).split(/[.;]/);
    for (const sentence of sentences) {
      if (/\bnames?\b/i.test(sentence) && /\bmasked\b/i.test(sentence)) {
        expect(sentence, sentence).toMatch(/\bnot masked\b/i);
      }
    }
  });

  it('describes the statement and reconcile features as the architect wrote them', () => {
    expect(m.worksToday[0].benefit).toContain('CSV, OFX, QFX or PDF statements');
    expect(m.worksToday[0].benefit).toMatch(/PDF reading is experimental/);
    expect(m.worksToday[1].benefit).toBe(
      'Reconcile a bank or card account with its statement until the difference is $0.00, so mistakes show before tax time.',
    );
    expect(m.worksToday[1].sign).toBe('Reconcile until the difference is $0.00.');
    expect(m.worksToday[4].title).toBe('Your books stay on your PC');
  });

  it('never says reports print', () => {
    expect(JSON.stringify(m)).not.toMatch(/\bprint/i);
  });

  it('keeps the destination unreached until the owner says so', () => {
    expect(m.destinationReached).toBe(false);
    expect(m.note).toMatch(/destinationReached/);
    expect(m.note).toMatch(/owner/);
  });
});

describe('the four trust promises on the home page', () => {
  it('are exactly the four rows of the mockup trust table, in order, with its checks', () => {
    expect(m.home.trust.map((row) => row.promise)).toEqual([
      'Your books stay in one folder on your PC.',
      'The books file is encrypted.',
      'TrueBalance never sends your books anywhere.',
      'No AI reads your data.',
    ]);
    for (const row of m.home.trust) {
      expect(mockup).toContain(row.promise);
      expect(mockup).toContain(row.check);
    }
  });

  it('cite a line range in docs/trust.md that exists and is not blank', () => {
    for (const row of m.home.trust) {
      const [from, to] = rangeOf(row.source);
      expect(to, row.source).toBeLessThanOrEqual(trustLines.length);
      expect(from, row.source).toBeLessThanOrEqual(to);
      expect(trustLines.slice(from, to).join('\n').trim(), row.source).not.toBe('');
    }
  });

  it('cite the lines that carry each promise', () => {
    const cited = m.home.trust.map((row) => trustLines.slice(...rangeOf(row.source)).join('\n'));
    expect(cited[0]).toContain('Where your data lives');
    expect(cited[1]).toContain('encrypted');
    expect(cited[2]).toContain('TrueBalance never sends your books anywhere');
    expect(cited[3]).toContain('There is no AI');
  });
});

describe('the sign lines on the 3D sign', () => {
  it('are each 60 characters or fewer, and none is empty', () => {
    for (const sign of signs) {
      expect(sign.length, sign).toBeLessThanOrEqual(60);
      expect(sign.length, sign).toBeGreaterThan(0);
    }
  });

  it('give every road stop a sign', () => {
    for (const stop of stops) expect(stop.sign, stop.id).toBeTruthy();
  });
});

describe('every Product string on the real board', () => {
  // Product text never shows a ticket id, a wave or chunk number, a code span, a branch name or a seat.
  const plan = /\b(?:FT|BG|TD)-\d+|\bWave \d|\bChunk \d|`|\b(?:chore|feat|fix)\/|\bseat\b/i;

  it('has no plan-note word in the road or the upcoming waves', () => {
    const strings: string[] = [];
    for (const stop of stops) strings.push(stop.eyebrow, stop.title, stop.body, stop.sign, ...(stop.improving ?? []));
    for (const wave of upcoming(board, m)) strings.push(wave.goal, wave.detail);
    expect(strings.length).toBeGreaterThan(10);
    for (const text of strings) expect(text, text).not.toMatch(plan);
  });
});

function rangeOf(source: string): [number, number] {
  const match = /^docs\/trust\.md#L(\d+)-L(\d+)$/.exec(source);
  if (!match) throw new Error(`bad source ${source}`);
  return [Number(match[1]) - 1, Number(match[2])];
}
