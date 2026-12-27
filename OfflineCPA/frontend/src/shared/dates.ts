const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** BG-147: the one way the app writes a date, "Jan 5 2026". The ledger drops the year inside the book year. */
export function appDate(iso: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso);
  const month = match && MONTHS[Number(match[2]) - 1];
  return match && month ? `${month} ${Number(match[3])} ${match[1]}` : iso;
}

/** A moment, in this PC's own time: "Jan 5 2026, 3:04 PM". */
export function appDateTime(utc: string): string {
  const at = new Date(utc);
  if (Number.isNaN(at.getTime())) return utc;
  const time = at.toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' });
  return `${MONTHS[at.getMonth()]} ${at.getDate()} ${at.getFullYear()}, ${time}`;
}
