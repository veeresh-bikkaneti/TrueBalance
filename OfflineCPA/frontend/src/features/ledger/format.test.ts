import { describe, expect, it } from 'vitest';
// The templates are checked against the real seed charts, which live outside the feature.
/* eslint-disable no-restricted-imports */
import household from '../../../../src/Infrastructure/Seed/household.json';
import sCorporation from '../../../../src/Infrastructure/Seed/s-corporation.json';
import soleProprietor from '../../../../src/Infrastructure/Seed/sole-proprietor.json';
import { blankLines, openingAmountsFrom, openingDraft, parseBookDate, TEMPLATES, type ChartAccount } from './format';

const account = (accountId: string, type: string): ChartAccount => ({ accountId, code: accountId, name: accountId, type, isActive: true });
const chart = [account('bank', 'asset'), account('card', 'liability'), account('equity', 'equity')];
const amountsOf = (amounts: Record<string, string>) =>
  Object.fromEntries(openingDraft(chart, amounts, 'equity').lines.map((line) => [line.accountId, line.amount]));

describe('opening balance signs', () => {
  it('posts a normal asset as a debit and a normal liability as a credit', () => {
    expect(amountsOf({ bank: '100', card: '30' })).toEqual({ bank: 100, card: -30, equity: -70 });
  });

  it('posts an overdrawn bank account as a credit', () => {
    expect(amountsOf({ bank: '-40' })).toEqual({ bank: -40, equity: 40 });
  });

  it('posts a liability with a debit balance as a debit', () => {
    expect(amountsOf({ card: '-25' })).toEqual({ card: 25, equity: -25 });
  });

  it('refuses to post over text that is not a number, so no posted figure is dropped', () => {
    for (const typo of ['5200.5O', '(40)']) {
      const draft = openingDraft(chart, { bank: typo, card: '300' }, 'equity');
      expect(draft.ok).toBe(false);
      expect(draft.unreadable).toEqual(['bank']);
    }
    expect(openingDraft(chart, { bank: '', card: '300' }, 'equity').ok).toBe(true);
  });

  it('shows posted figures back the way they were typed', () => {
    const typed = { bank: '-40.00', card: '-25.00' };
    expect(openingAmountsFrom(chart, openingDraft(chart, typed, 'equity').lines)).toEqual(typed);
  });
});

describe('journal templates', () => {
  const seeds = [household, sCorporation, soleProprietor];
  const names = (id: keyof typeof TEMPLATES, kind: string) => {
    const seed = seeds.find((item) => item.kind === kind)!;
    return TEMPLATES[id][kind]!.map((line) => seed.accounts.find((item) => item.code === line.code)?.name);
  };
  const payrollNames = (wages: string, cash: string) => {
    const [federal, state, social, medicare, unemployment] = ['Federal Income Tax Withholding', 'State Income Tax Withholding', 'Social Security Tax', 'Medicare Tax', 'Unemployment Tax'].map((name) => `${name} Payable`);
    const employer = 'Employer Payroll Taxes';
    return [wages, federal, state, social, medicare, cash, employer, social, employer, medicare, employer, unemployment];
  };

  it('resolves every payroll line to the intended account on each business chart', () => {
    expect(names('payroll', 'sole-proprietor')).toEqual(payrollNames('Wages', 'Operating Checking'));
    expect(names('payroll', 's-corporation')).toEqual(payrollNames('Salaries and Wages', 'Cash'));
  });

  it('resolves the owner and depreciation templates on the chart that offers them', () => {
    expect(names('owner', 'sole-proprietor')).toEqual(['Operating Checking', 'Owner Contributions']);
    expect(names('depreciation', 'sole-proprietor')).toEqual(['Depreciation', 'Accumulated Depreciation']);
  });

  it('offers the owner and depreciation templates on S corporation books too', () => {
    expect(TEMPLATES.owner['s-corporation']).toBeDefined();
    expect(TEMPLATES.depreciation['s-corporation']).toBeDefined();
    expect(names('owner', 's-corporation')).toEqual(['Cash', 'Capital Stock']);
    expect(names('depreciation', 's-corporation')).toEqual(['Depreciation', 'Accumulated Depreciation']);
  });

  it('offers nothing a chart cannot resolve, and nothing on household books', () => {
    for (const [id, byKind] of Object.entries(TEMPLATES)) {
      expect(byKind.household).toBeUndefined();
      for (const kind of Object.keys(byKind)) expect(names(id as keyof typeof TEMPLATES, kind)).not.toContain(undefined);
    }
  });
});

describe('blank journal lines', () => {
  it('carries no pre-filled amount, so a fresh form starts empty', () => {
    const lines = blankLines();
    expect(lines.length).toBeGreaterThanOrEqual(2);
    for (const line of lines) {
      expect(line.accountId).toBe('');
      expect(line.debit).toBe('');
      expect(line.credit).toBe('');
      expect(line.memo).toBe('');
    }
  });
});

describe('parseBookDate', () => {
  it('reads an ISO date the same as the long form', () => {
    expect(parseBookDate('2026-01-31', 2026)).toBe('2026-01-31');
    expect(parseBookDate('2026-01-31', null)).toBe('2026-01-31');
    expect(parseBookDate('2026-01-31', 2026)).toBe(parseBookDate('Jan 31, 2026', 2026));
    expect(parseBookDate('2026-01-31', 2026)).toBe(parseBookDate('Jan 31', 2026));
  });

  it('reads the long form with or without the comma before the year', () => {
    expect(parseBookDate('Jan 31 2026', 2026)).toBe('2026-01-31');
    expect(parseBookDate('Jan 31, 2026', 2026)).toBe('2026-01-31');
  });

  it('still returns null for garbage and impossible dates', () => {
    expect(parseBookDate('not a date', 2026)).toBeNull();
    expect(parseBookDate('', 2026)).toBeNull();
    expect(parseBookDate('2026-02-30', 2026)).toBeNull();
    expect(parseBookDate('2026-13-01', 2026)).toBeNull();
    expect(parseBookDate('2026-1-5', 2026)).toBeNull();
  });
});
