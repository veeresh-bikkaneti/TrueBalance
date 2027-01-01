import { useEffect, useState } from 'react';

import { api } from './api';

/** Only the part of the book settings this hook needs. */
interface BooksSettings {
  current: { taxYear: number } | null;
}

export interface BookTaxYearState {
  /** The tax year of the open books, or null while no books exist or the read failed. */
  taxYear: number | null;
  /** False until the read has finished, whatever its answer. */
  settled: boolean;
}

/**
 * The tax year of the open books plus whether the read has finished. A screen that must not load
 * a guessed year first waits for `settled`.
 */
export function useBookTaxYearState(): BookTaxYearState {
  const [state, setState] = useState<BookTaxYearState>({ taxYear: null, settled: false });

  useEffect(() => {
    let active = true;
    api<BooksSettings>('/books/settings')
      .then((data) => {
        if (active) setState({ taxYear: data.current?.taxYear ?? null, settled: true });
      })
      .catch(() => {
        // No books yet, or the read failed: the screen falls back to a year of its own.
        if (active) setState({ taxYear: null, settled: true });
      });
    return () => {
      active = false;
    };
  }, []);

  return state;
}

/**
 * The tax year of the open books, or null until a read succeeds and while no books exist.
 * A screen uses it as its default year, so the picker follows the books and not the computer clock.
 */
export function useBookTaxYear(): number | null {
  return useBookTaxYearState().taxYear;
}
