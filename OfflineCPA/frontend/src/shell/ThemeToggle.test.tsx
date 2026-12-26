import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, expect, it } from 'vitest';
import { applyTheme, readTheme } from '../shared/theme';
import { ThemeToggle } from './ThemeToggle';

afterEach(() => {
  document.cookie = 'tb-theme=; path=/; max-age=0';
  applyTheme('system');
});

it('overrides the computer setting, remembers the choice, and lets System take over again', () => {
  const first = render(<ThemeToggle />);
  expect((screen.getByLabelText('System') as HTMLInputElement).checked).toBe(true);

  fireEvent.click(screen.getByLabelText('Dark'));
  expect(document.documentElement.dataset.theme).toBe('dark');
  first.unmount();

  // A fresh start reads the kept choice.
  applyTheme('system');
  applyTheme(readTheme());
  expect(document.documentElement.dataset.theme).toBe('dark');
  render(<ThemeToggle />);
  expect((screen.getByLabelText('Dark') as HTMLInputElement).checked).toBe(true);

  fireEvent.click(screen.getByLabelText('System'));
  expect(document.documentElement.dataset.theme).toBeUndefined();
});

it('names the phone-width button after the current choice, opens on click and closes on Escape', () => {
  render(<ThemeToggle />);
  const button = screen.getByRole('button', { name: 'Theme: System' });
  expect(button.getAttribute('aria-expanded')).toBe('false');

  fireEvent.click(button);
  expect(button.getAttribute('aria-expanded')).toBe('true');
  fireEvent.click(screen.getByLabelText('Dark'));
  expect(screen.getByRole('button', { name: 'Theme: Dark' })).toBe(button);

  fireEvent.keyDown(screen.getByLabelText('Dark'), { key: 'Escape' });
  expect(button.getAttribute('aria-expanded')).toBe('false');
  expect(document.activeElement).toBe(button);
});
