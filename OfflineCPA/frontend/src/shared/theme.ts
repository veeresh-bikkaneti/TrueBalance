export type ThemeChoice = 'system' | 'light' | 'dark';

export const THEME_CHOICES: ThemeChoice[] = ['system', 'light', 'dark'];

const COOKIE = 'tb-theme';
const YEAR_SECONDS = 365 * 24 * 60 * 60;

/** The kept choice; "system" when none was made. */
export const readTheme = (): ThemeChoice => {
  const kept = document.cookie.split('; ').find((part) => part.startsWith(`${COOKIE}=`))?.slice(COOKIE.length + 1);
  return THEME_CHOICES.find((choice) => choice === kept) ?? 'system';
};

/** theme.css reads data-theme; without it the computer's own setting decides. */
export const applyTheme = (choice: ThemeChoice) => {
  if (choice === 'system') delete document.documentElement.dataset.theme;
  else document.documentElement.dataset.theme = choice;
};

/**
 * Keeps the choice in a cookie, not localStorage: the app opens on a new local port each time, and
 * localStorage belongs to one port. The cookie holds only this word and never leaves 127.0.0.1.
 */
export const chooseTheme = (choice: ThemeChoice) => {
  document.cookie = `${COOKIE}=${choice}; path=/; max-age=${YEAR_SECONDS}; SameSite=Strict`;
  applyTheme(choice);
};
