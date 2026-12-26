import { useRef, useState } from 'react';

import { ThemeIcon } from '../shared/icons';
import { chooseTheme, readTheme, THEME_CHOICES, type ThemeChoice } from '../shared/theme';

const LABEL: Record<ThemeChoice, string> = { system: 'System', light: 'Light', dark: 'Dark' };

/**
 * BG-273: System follows the computer; Light and Dark override it. Approved in docs/mockups/w5-toggle-and-picker.html.
 * Under 480px wide theme.css hides the three choices behind the icon button; wider, it hides the button.
 */
export function ThemeToggle() {
  const [theme, setTheme] = useState(readTheme);
  const [open, setOpen] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  return (
    <div
      className={open ? 'theme open' : 'theme'}
      onKeyDown={(e) => {
        if (e.key !== 'Escape' || !open) return;
        setOpen(false);
        button.current?.focus();
      }}
      onBlur={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false);
      }}
    >
      <button
        ref={button}
        type="button"
        className="theme-btn"
        aria-label={`Theme: ${LABEL[theme]}`}
        aria-expanded={open}
        aria-controls="theme-choices"
        onClick={() => setOpen(!open)}
      >
        <ThemeIcon />
      </button>
      <fieldset id="theme-choices" className="theme-toggle" aria-label="Theme">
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
    </div>
  );
}
