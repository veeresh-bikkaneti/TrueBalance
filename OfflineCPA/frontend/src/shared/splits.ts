/**
 * Split lines: one amount of money filed under several categories.
 * Both screens that split (sorting imported rows and expenses) post the same shape, so the
 * typed-text rules live here once: whole cents, at most two decimals, and lines that add up.
 */

/** One line of a split: the category and the amount as typed. */
export interface SplitDraft {
  categoryAccountId: string;
  amount: string;
}

/** One line as the API takes it: the category and its positive share, in dollars. */
export interface SplitLine {
  categoryAccountId: string;
  amount: number;
}

/** Dollars typed by a person, as whole cents. Null unless it is a plain amount with at most two decimals. */
export function parseCents(text: string): number | null {
  const trimmed = text.trim();
  return /^\d+(\.\d{1,2})?$/.test(trimmed) ? Math.round(Number(trimmed) * 100) : null;
}

export function toCents(value: number): number {
  return Math.round(value * 100);
}

export function fromCents(cents: number): number {
  return cents / 100;
}

export function money(value: number): string {
  return (value < 0 ? '-' : '') + Math.abs(value).toFixed(2);
}

/** The part of the total the typed lines do not cover yet, in whole cents. */
export function leftToSplitCents(totalCents: number, lines: readonly SplitDraft[]): number {
  return totalCents - lines.reduce((sum, line) => sum + (parseCents(line.amount) ?? 0), 0);
}

/** Post stays off until every line names a category, holds a positive amount, and the lines equal the total. */
export function splitsAddUp(totalCents: number, lines: readonly SplitDraft[]): boolean {
  if (lines.length === 0) return false;
  const everyLineFilled = lines.every((line) => line.categoryAccountId !== '' && (parseCents(line.amount) ?? 0) > 0);
  return everyLineFilled && leftToSplitCents(totalCents, lines) === 0;
}

/** The typed lines as the API takes them. Callers post only once {@link splitsAddUp} says yes. */
export function toSplitLines(lines: readonly SplitDraft[]): SplitLine[] {
  return lines.map((line) => ({ categoryAccountId: line.categoryAccountId, amount: fromCents(parseCents(line.amount) ?? 0) }));
}
