/** The line's words without its day and money, so no number is ever guessed for the person. */
export const wordsOf = (text: string) =>
  text
    .split(/[\s|]+/)
    .filter((w) => w && !/^[^\p{L}[]*\d[^\p{L}]*$/u.test(w))
    .join(' ');
