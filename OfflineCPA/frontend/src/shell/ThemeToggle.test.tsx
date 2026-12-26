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
