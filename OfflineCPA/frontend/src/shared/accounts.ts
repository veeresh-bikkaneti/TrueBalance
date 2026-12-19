export interface AccountOption {
  accountId: string;
  code: string;
  name: string;
  type?: string;
  isActive?: boolean;
  accountKind?: string | null;
}

const BANK_OR_CARD_KINDS = new Set(['bank', 'cash', 'creditcard', 'credit_card']);

/**
 * Filters chart accounts to active bank/cash or credit card accounts for statement pickers.
 * Falls back to active asset/liability accounts when a chart/fixture omits `accountKind`.
 */
export function filterBankOrCardAccounts<T extends AccountOption>(all: readonly T[]): T[] {
  const hasKinds = all.some((a) => Boolean(a.accountKind));
  return all.filter((a) => {
    if (a.isActive === false) return false;
    if (hasKinds) {
      return Boolean(a.accountKind) && BANK_OR_CARD_KINDS.has(a.accountKind!.toLowerCase());
    }
    return !a.type || a.type === 'asset' || a.type === 'liability';
  });
}
