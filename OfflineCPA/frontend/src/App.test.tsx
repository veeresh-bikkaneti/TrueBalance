import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import App from './App';

describe('App', () => {
  it('shows Home at #/ with the app name and the path', () => {
    window.location.hash = '#/';
    render(<App />);

    expect(screen.getByRole('heading', { level: 1, name: 'TrueBalance' })).toBeTruthy();
    expect(screen.getByRole('navigation', { name: 'Setup path' })).toBeTruthy();
  });

  it('shows the not-found page at #/nowhere', () => {
    window.location.hash = '#/nowhere';
    render(<App />);

    expect(screen.getByRole('heading', { name: 'Page not found' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Go to Home' }).getAttribute('href')).toBe('#/');
  });
});
