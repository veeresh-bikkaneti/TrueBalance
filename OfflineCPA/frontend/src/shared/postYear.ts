/**
 * F1/BG-202: the one year notice, shared by the journal form, Sort and the paper check screen.
 * Returns the year a row posts to when its date is outside the books' tax year; null when the
 * date is inside it, or when the text carries no year at all (so the books' year applies).
 */
export function yearOutsideBookYear(dateText: string | null | undefined, bookYear: number | null): number | null {
  if (bookYear === null) return null;
  const text = String(dateText ?? '').trim();
  const iso = /^(\d{4})-\d{2}-\d{2}/.exec(text);
  // A paper prints its own date style, so read the four-digit year wherever it sits: 01/02/2026 or 2026-01-02.
  const slashed = /^\d{1,2}[/.-]\d{1,2}[/.-](\d{4})$/.exec(text);
  const year = iso ? Number(iso[1]) : slashed ? Number(slashed[1]) : null;
  if (year === null || year === bookYear) return null;
  return year;
}

/** The notice sentence every screen shows for the same row. */
export function yearNotice(dateText: string | null | undefined, bookYear: number | null): string | null {
  const year = yearOutsideBookYear(dateText, bookYear);
  return year === null ? null : `This posts to ${year}`;
}
