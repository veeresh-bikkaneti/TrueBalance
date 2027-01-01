import { useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';
import type { CandidateQuery } from '../../shared/EntryChoice';
import { money, parseCents } from '../../shared/splits';

export const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

/** Dollars from "1250.00" or "1,250", or null when it is not a plain amount with at most two decimals. */
export const dollars = (raw: string): number | null => {
  const cents = parseCents(raw.replace(/[,\s]/g, ''));
  return cents === null ? null : cents / 100;
};

/** "$1,250.00". money() gives the digits only, so this adds the dollar sign and the commas. */
export const usd = (value: number) => {
  const [whole, cents] = money(Math.abs(value)).split('.');
  return `${value < 0 ? '-' : ''}$${whole.replace(/\B(?=(\d{3})+(?!\d))/g, ',')}.${cents}`;
};

/** What the "already in books" list searches for. Null until the account, date and amount are filled in. */
export const candidateQuery = (accountId: string, amount: number | null, date: string): CandidateQuery | null =>
  accountId !== '' && date !== '' && amount !== null && amount > 0 ? { accountId, amount, date } : null;

/**
 * Asks the server for the Dr/Cr table of a body. Only a preview for the body on screen counts as fresh.
 * Nothing posts here; the caller memoizes `body` so the request runs once per change.
 */
export function usePreview<B, P>(body: B | null, fetchPreview: (body: B) => Promise<P>) {
  const [result, setResult] = useState<{ key: string; data: P } | null>(null);
  const [error, setError] = useState('');

  useEffect(() => {
    let active = true;
    setResult(null);
    setError('');
    if (body !== null) {
      fetchPreview(body)
        .then((data) => {
          if (active) setResult({ key: JSON.stringify(body), data });
        })
        .catch((failure: unknown) => {
          if (active) setError(errorText(failure));
        });
    }
    return () => {
      active = false;
    };
  }, [body, fetchPreview]);

  const fresh = body !== null && result !== null && result.key === JSON.stringify(body) ? result.data : null;
  return { preview: fresh, error, checking: body !== null && fresh === null && error === '' };
}
