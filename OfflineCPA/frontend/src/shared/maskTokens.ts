/**
 * BG-180: a raw PII mask token — [ADDR fp:...], [ACCT ****1234 fp:...] — is a
 * matching artifact, not human words. Composed screen text (reasons, warnings,
 * statuses) reads it as a raw artifact, so those surfaces render it as plain
 * words through this one helper.
 *
 * Raw record views keep the tokens on purpose (the drill-down table, the privacy
 * screen): there the token IS the masked value. This helper is only for composed
 * text, and the token shape mirrors Domain/Pii/PiiPolicy.TokenFor.
 */

const TOKEN_WORDS: Record<string, string> = {
  SSN: 'a tax ID number',
  EIN: 'a tax ID number',
  ABA: 'a routing number',
  ACCT: 'an account number',
  CARD: 'a card number',
  DOB: 'a date of birth',
  ADDR: 'an address',
  PHONE: 'a phone number',
  EMAIL: 'an email address',
  PII: 'masked details',
};

const MASK_TOKEN = /\[(SSN|EIN|ABA|ACCT|CARD|DOB|ADDR|PHONE|EMAIL|PII)(?:\s\*{4}\d{1,4})?\sfp:[0-9a-f]+\]/gi;

/** Replaces every raw mask token in composed text with the words a person reads. */
export function humanizeMaskTokens(text: string): string {
  return text.replace(MASK_TOKEN, (_match, label: string) => TOKEN_WORDS[label.toUpperCase()] ?? 'masked details');
}
