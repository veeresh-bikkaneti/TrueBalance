import { describe, expect, it } from 'vitest';
import { stageRows, stageSentence } from '../src/data/boardStages';
import type { Pull } from '../src/data/loadSite';
import type { Row } from '../src/data/parseBacklog';

const row = (id: string, over: Partial<Row> = {}): Row => ({
  id,
  kind: id.slice(0, 2) as Row['kind'],
  done: false,
  severity: 'Should',
  epic: 'E1',
  feature: 'F1.1',
  status: 'Backlog',
  seat: '',
  gap: 'A ticket',
  evidence: '',
  prs: [],
  later: false,
  platform: 'Windows',
  ...over,
});

const pull = (number: number, over: Partial<Pull> = {}): Pull => ({
  number,
  title: 'An unrelated change',
  state: 'open',
  merged: false,
  url: `https://example.test/pull/${number}`,
  mergedAt: null,
  mergeCommitSha: null,
  draft: false,
  labels: [],
  body: null,
  headRef: null,
  ...over,
});

/** The stage and the PR the page shows for one id, given the rows and the pull list. */
const stageOf = (id: string, pulls: Pull[], rows: Row[] = [row(id)]) => {
  const found = stageRows(rows, pulls).items.find((item) => item.row.id === id);
  return { stage: found?.stage, pr: found?.pr ?? null };
};

describe('the stage rule', () => {
  it('is New when no PR names the ticket', () => {
    expect(stageOf('FT-001', [pull(1, { title: 'Something else' })])).toEqual({ stage: 'New', pr: null });
  });

  it('is In progress for an open draft that names it', () => {
    expect(stageOf('FT-001', [pull(2, { title: 'FT-001 start', draft: true })])).toEqual({ stage: 'In progress', pr: 2 });
  });

  it('is PR for an open ready PR with no qa label', () => {
    expect(stageOf('FT-001', [pull(3, { title: 'FT-001 ready' })])).toEqual({ stage: 'PR', pr: 3 });
  });

  it('is QA for an open PR with the qa label, draft or not', () => {
    expect(stageOf('FT-001', [pull(4, { title: 'FT-001 in QA', draft: true, labels: ['qa'] })])).toEqual({ stage: 'QA', pr: 4 });
    expect(stageOf('FT-001', [pull(5, { title: 'FT-001 in QA', labels: ['QA'] })])).toEqual({ stage: 'QA', pr: 5 });
  });

  it('is Delivered for a merged PR that names it with no part mark', () => {
    expect(stageOf('FT-001', [pull(6, { title: 'FT-001 shipped', state: 'closed', merged: true })])).toEqual({
      stage: 'Delivered',
      pr: 6,
    });
  });

  it('is Delivered for a ticked row, with no PR to link', () => {
    expect(stageOf('FT-001', [], [row('FT-001', { done: true, status: 'Done' })])).toEqual({ stage: 'Delivered', pr: null });
  });

  it('counts a head branch name as naming the ticket', () => {
    expect(stageOf('TD-094', [pull(7, { headRef: 'feat/td-094-rules', state: 'closed', merged: true })], [row('TD-094')])).toEqual({
      stage: 'Delivered',
      pr: 7,
    });
  });

  it('ignores a closed PR that was not merged', () => {
    expect(stageOf('FT-001', [pull(8, { title: 'FT-001 abandoned', state: 'closed' })])).toEqual({ stage: 'New', pr: null });
  });

  it('does not deliver an id with a part mark after it, even when merged', () => {
    expect(stageOf('FT-001', [pull(9, { title: 'FT-001 part 1', state: 'closed', merged: true })]).stage).toBe('New');
    expect(stageOf('FT-001', [pull(10, { title: 'FT-001 (partial)', state: 'closed', merged: true })]).stage).toBe('New');
  });

  it('does not deliver an id with a part mark before it, even when merged', () => {
    expect(stageOf('FT-001', [pull(11, { title: 'Partial FT-001 work', state: 'closed', merged: true })]).stage).toBe('New');
    expect(stageOf('FT-001', [pull(12, { title: 'Part of FT-001', state: 'closed', merged: true })]).stage).toBe('New');
  });

  it('does not deliver from a body-only mention, even when merged', () => {
    expect(stageOf('FT-001', [pull(13, { title: 'Something else', body: 'Closes FT-001.', state: 'closed', merged: true })])).toEqual({
      stage: 'New',
      pr: null,
    });
  });

  it('ignores a part mark in the body when the title names the id cleanly', () => {
    expect(stageOf('FT-001', [pull(14, { title: 'FT-001 done', body: 'Part of FT-001 only.', state: 'closed', merged: true })])).toEqual({
      stage: 'Delivered',
      pr: 14,
    });
  });

  it('blocks delivery when a title mention is marked part, even if another title mention is clean', () => {
    expect(stageOf('FT-001', [pull(27, { title: 'FT-001 done, FT-001 part 2', state: 'closed', merged: true })]).stage).toBe('New');
  });

  it('blocks delivery when a head branch mention is marked part, in lowercase', () => {
    expect(stageOf('TD-038', [pull(28, { title: 'Other change', headRef: 'feat/td-038-part', state: 'closed', merged: true })], [row('TD-038')]).stage).toBe('New');
    expect(stageOf('TD-038', [pull(29, { title: 'TD-038 done', headRef: 'td-038-partial-2', state: 'closed', merged: true })], [row('TD-038')]).stage).toBe('New');
  });

  it('still counts a body-only mention for an open draft', () => {
    expect(stageOf('FT-001', [pull(30, { title: 'Something else', body: 'Works on FT-001', draft: true })])).toEqual({ stage: 'In progress', pr: 30 });
  });

  it('still shows an open PR with a part mark at its stage', () => {
    expect(stageOf('FT-001', [pull(15, { title: 'FT-001 part 2', draft: true })])).toEqual({ stage: 'In progress', pr: 15 });
  });

  it('matches whole words only: TD-03 is not TD-038', () => {
    const rows = [row('TD-03'), row('TD-038')];
    const pulls = [pull(16, { title: 'TD-038 start', draft: true })];
    expect(stageOf('TD-03', pulls, rows)).toEqual({ stage: 'New', pr: null });
    expect(stageOf('TD-038', pulls, rows)).toEqual({ stage: 'In progress', pr: 16 });
  });

  it('matches ids in any case', () => {
    expect(stageOf('FT-001', [pull(17, { title: 'ft-001 lower case', draft: true })])).toEqual({ stage: 'In progress', pr: 17 });
  });

  it('ranks Delivered above QA', () => {
    expect(
      stageOf('FT-001', [pull(18, { title: 'FT-001 shipped', state: 'closed', merged: true }), pull(19, { title: 'FT-001 again', labels: ['qa'] })]),
    ).toEqual({ stage: 'Delivered', pr: 18 });
  });

  it('ranks QA above PR', () => {
    expect(stageOf('FT-001', [pull(20, { title: 'FT-001 ready' }), pull(21, { title: 'FT-001 qa', labels: ['qa'] })])).toEqual({
      stage: 'QA',
      pr: 21,
    });
  });

  it('ranks PR above In progress', () => {
    expect(stageOf('FT-001', [pull(22, { title: 'FT-001 draft', draft: true }), pull(23, { title: 'FT-001 ready' })])).toEqual({
      stage: 'PR',
      pr: 23,
    });
  });

  it('links the newest PR in the winning stage', () => {
    expect(stageOf('FT-001', [pull(24, { title: 'FT-001 old' }), pull(25, { title: 'FT-001 new' })])).toEqual({ stage: 'PR', pr: 25 });
  });
});

describe('the fallback and the empty list', () => {
  it('maps the backlog status when the pull list did not load', () => {
    const rows = [
      row('FT-001', { status: 'Backlog' }),
      row('FT-002', { status: 'Ready' }),
      row('FT-003', { status: 'In progress' }),
      row('FT-004', { status: 'In review' }),
      row('FT-005', { done: true, status: 'Done' }),
    ];
    const staging = stageRows(rows, null);
    expect(staging.live).toBe(false);
    expect(staging.items.map((item) => item.stage)).toEqual(['New', 'New', 'In progress', 'PR', 'Delivered']);
  });

  it('treats an empty pull list as a live answer, not a failure', () => {
    const staging = stageRows([row('FT-001')], []);
    expect(staging.live).toBe(true);
    expect(staging.items[0].stage).toBe('New');
  });
});

describe('the PR a Delivered card links', () => {
  it('links the newest PR the backlog evidence names when no pull names the ticket', () => {
    const found = stageRows([row('FT-001', { done: true, status: 'Done', prs: [12, 30] })], []).items[0];
    expect(found).toMatchObject({ stage: 'Delivered', pr: 30 });
  });

  it('keeps the evidence PR when the pull list did not load', () => {
    const found = stageRows([row('FT-001', { done: true, status: 'Done', prs: [12] })], null).items[0];
    expect(found).toMatchObject({ stage: 'Delivered', pr: 12 });
  });

  it('prefers a merged PR that names the ticket over the evidence', () => {
    const rows = [row('FT-001', { done: true, status: 'Done', prs: [12] })];
    expect(stageOf('FT-001', [pull(40, { title: 'FT-001 done', merged: true, state: 'closed' })], rows)).toEqual({ stage: 'Delivered', pr: 40 });
  });
});

describe('the plain counts', () => {
  it('says how many tickets sit in each stage', () => {
    const rows = [row('FT-001'), row('FT-002', { done: true, status: 'Done' }), row('FT-003')];
    const items = stageRows(rows, [pull(26, { title: 'FT-001 draft', draft: true })]).items;
    expect(stageSentence(items)).toBe('1 in progress, 0 in PR, 0 in QA, 1 delivered, 1 new');
  });
});
