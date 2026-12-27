import { expect, it } from 'vitest';

import { appDate, appDateTime } from './dates';

it('writes every date one way', () => {
  expect(appDate('2026-01-05')).toBe('Jan 5 2026');
  expect(appDate('2026-12-31T23:59:00Z')).toBe('Dec 31 2026');
  expect(appDate('not a date')).toBe('not a date');
  expect(appDateTime(new Date(2026, 0, 5, 15, 4).toISOString())).toBe('Jan 5 2026, 3:04 PM');
});
