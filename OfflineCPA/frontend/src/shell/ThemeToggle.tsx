import { useState } from 'react';

import { chooseTheme, readTheme, THEME_CHOICES, type ThemeChoice } from '../shared/theme';

const LABEL: Record<ThemeChoice, string> = { system: 'System', light: 'Light', dark: 'Dark' };

/** BG-273: System follows the computer; Light and Dark override it. Approved in docs/mockups/w5-toggle-and-picker.html. */
export function ThemeToggle() {
  const [theme, setTheme] = useState(readTheme);
  return (
    <fieldset className="theme-toggle" aria-label="Theme">
      {THEME_CHOICES.map((choice) => (
        <label key={choice}>
          <input
            type="radio"
            name="theme"
            checked={theme === choice}
            onChange={() => {
              chooseTheme(choice);
              setTheme(choice);
            }}
          />
          {LABEL[choice]}
        </label>
      ))}
    </fieldset>
  );
}
