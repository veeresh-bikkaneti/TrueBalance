import { expect, it } from 'vitest';

import { batchCaption, isBatchWaiting } from './inboxRule';

it('counts only batches that still need a person (BG-302) and says when one is all posted (BG-303)', () => {
  expect(isBatchWaiting({ status: 'staged', waiting: 2 })).toBe(true);
  expect(isBatchWaiting({ status: 'queued', resetCount: 0, waiting: 0 })).toBe(true);
  expect(isBatchWaiting({ status: 'staged', waiting: 0 })).toBe(false);
  expect(isBatchWaiting({ status: 'queued', resetCount: 1, waiting: 0 })).toBe(false);
  expect(batchCaption('.csv', 'staged', 0, 0)).toBe('CSV, posted, nothing left to sort');
  expect(batchCaption('.csv', 'staged', 0, 2)).toBe('CSV, ready to sort');
});
