import { render, screen } from '@testing-library/react';
import type { ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ErrorBoundary } from './ErrorBoundary';

function Explodes(): ReactNode {
  throw new Error('Cannot read properties of undefined');
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe('ErrorBoundary', () => {
  it('draws its children when nothing throws', () => {
    render(
      <ErrorBoundary>
        <p>Papers</p>
      </ErrorBoundary>,
    );
    expect(screen.getByText('Papers')).toBeTruthy();
  });

  it('shows a plain-words panel in the root, not an empty window', () => {
    // React prints a caught error itself; the boundary itself writes nothing to a log.
    vi.spyOn(console, 'error').mockImplementation(() => {});
    render(
      <div id="root">
        <ErrorBoundary>
          <Explodes />
        </ErrorBoundary>
      </div>,
    );

    const panel = screen.getByRole('alert');
    expect(panel.textContent).toContain('This screen could not load.');
    expect(panel.textContent).toContain('Your books are safe on this PC.');
    expect(panel.textContent).toContain('Cannot read properties of undefined');
    expect(screen.getByRole('link', { name: 'Go to Home' }).getAttribute('href')).toBe('#/');
    expect(document.getElementById('root')?.textContent).toContain('Your books are safe on this PC.');
  });
});
