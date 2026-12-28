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
 * An asset or liability account with no `accountKind` stays in: the person added it and may well bank there.
 */
export function filterBankOrCardAccounts<T extends AccountOption>(all: readonly T[]): T[] {
  return all.filter((a) => {
    if (a.isActive === false) return false;
    if (a.accountKind) return BANK_OR_CARD_KINDS.has(a.accountKind.toLowerCase());
    return !a.type || a.type === 'asset' || a.type === 'liability';
  });
}
