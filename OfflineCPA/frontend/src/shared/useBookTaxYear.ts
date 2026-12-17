import { useEffect, useState } from 'react';

import { api } from './api';

/** Only the part of the book settings this hook needs. */
interface BooksSettings {
  current: { taxYear: number } | null;
}

/**
 * The tax year of the open books, or null until a read succeeds and while no books exist.
 * A screen uses it as its default year, so the picker follows the books and not the computer clock.
 */
export function useBookTaxYear(): number | null {
  const [taxYear, setTaxYear] = useState<number | null>(null);

  useEffect(() => {
    let active = true;
    api<BooksSettings>('/books/settings')
      .then((data) => {
        if (active && data.current) setTaxYear(data.current.taxYear);
      })
      .catch(() => {
        // No books yet, or the read failed: the screen falls back to a year of its own.
      });
    return () => {
      active = false;
    };
  }, []);

  return taxYear;
}
