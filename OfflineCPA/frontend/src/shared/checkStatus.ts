/** The one mapping from a paper check's status to how it looks. A check that did not run is neutral: never green, never amber (BG-272). */
export function checkLook(status: string): { tone: 'ok' | 'warn' | 'neutral'; label: string } {
  if (status === 'passed') return { tone: 'ok', label: 'passed' };
  if (status === 'notChecked') return { tone: 'neutral', label: 'not checked' };
  return { tone: 'warn', label: status };
}
