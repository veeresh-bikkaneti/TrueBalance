import { expect, it } from 'vitest';
import { filterBankOrCardAccounts } from './accounts';

// An S corporation now has account kinds; an account the user added and never gave a kind must stay pickable.
it('keeps banks, cards and accounts with no kind, and leaves out other kinds', () => {
  const account = (code: string, type: string, accountKind: string | null) => ({ accountId: code, code, name: code, type, accountKind });
  const picked = filterBankOrCardAccounts([
    account('1000', 'asset', 'bank'), account('2300', 'liability', 'creditCard'), account('1050', 'asset', null),
    account('1200', 'asset', 'inventory'), account('2260', 'liability', 'salesTaxPayable'), account('5000', 'expense', null),
  ]);
  expect(picked.map((a) => a.code)).toEqual(['1000', '2300', '1050']);
});
