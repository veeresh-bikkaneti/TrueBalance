import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { Footer, Header, ViewProvider } from '../src/shell/shell';
import { siteUrl } from '../src/shell/site';

beforeEach(() => {
  localStorage.clear();
  delete document.documentElement.dataset.view;
  document.documentElement.dataset.root = './';
});
afterEach(() => {
  cleanup();
  document.documentElement.dataset.root = './';
});

const renderHeader = (props: { active: string; views?: boolean }) =>
  render(
    <ViewProvider>
      <Header {...props} />
    </ViewProvider>,
  );

describe('siteUrl', () => {
  it('builds every link from the page root', () => {
    expect(siteUrl('board/')).toBe('./board/');
    document.documentElement.dataset.root = '../';
    expect(siteUrl('board/')).toBe('../board/');
    expect(siteUrl('')).toBe('../');
  });
});

describe('Header', () => {
  it('lists the six pages in order with the new URLs', () => {
    renderHeader({ active: 'Board' });
    const links = screen.getAllByRole('link').filter((a) => a.closest('nav'));
    expect(links.map((a) => a.textContent)).toEqual(['Home', 'Screens', 'Feature map', 'Board', 'Roadmap', 'Help']);
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['./', './screens/', './features/', './board/', './roadmap/', './help/']);
    expect(screen.getByRole('link', { name: 'Board' }).getAttribute('aria-current')).toBe('page');
  });

  it('shows the Product and Tech switch only where views is set', () => {
    renderHeader({ active: 'Home' });
    expect(screen.queryByRole('group', { name: 'Which view to read' })).toBeNull();
  });

  it('ignores a stored Tech view on pages without a switch', () => {
    localStorage.setItem('tb.view', 'tech');
    renderHeader({ active: 'Screens' });
    expect(document.documentElement.dataset.view).toBe('product');
  });

  it('applies a stored Tech view where the switch is shown', () => {
    localStorage.setItem('tb.view', 'tech');
    renderHeader({ active: 'Board', views: true });
    expect(document.documentElement.dataset.view).toBe('tech');
    expect(screen.getByRole('button', { name: 'Tech' }).getAttribute('aria-pressed')).toBe('true');
  });

  it('opens the small-screen menu and closes it on Escape, returning focus to the button', () => {
    renderHeader({ active: 'Home', views: true });
    const menu = screen.getByRole('button', { name: 'Menu' });
    expect(menu.getAttribute('aria-expanded')).toBe('false');
    expect(menu.getAttribute('aria-controls')).toBe('site-menu');
    fireEvent.click(menu);
    expect(menu.getAttribute('aria-expanded')).toBe('true');
    expect(document.getElementById('site-menu')?.dataset.open).toBe('true');
    act(() => {
      menu.focus();
      fireEvent.keyDown(menu, { key: 'Escape' });
    });
    expect(menu.getAttribute('aria-expanded')).toBe('false');
    expect(document.activeElement).toBe(menu);
  });
});

describe('Footer', () => {
  it('states the disclaimer and links the site', () => {
    render(<Footer />);
    expect(screen.getByText('TrueBalance helps you keep records. It is not tax or legal advice.')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Source on GitHub' }).getAttribute('href')).toContain('github.com/veeresh-bikkaneti/TrueBalance');
    expect(screen.getByRole('link', { name: 'Trust' }).getAttribute('href')).toContain('docs/trust.md');
    expect(screen.getByRole('link', { name: 'Roadmap' }).getAttribute('href')).toBe('./roadmap/');
  });

  it('shows the data date only once the data loaded', () => {
    render(<Footer />);
    expect(screen.queryByText(/Project data/)).toBeNull();
  });

  it('shows the date, and the saved-copy line when stale', () => {
    render(<Footer asOf="2026-12-01" stale={false} />);
    expect(screen.getByText('Project data as of 2026-12-01.')).toBeTruthy();
    expect(screen.queryByText(/saved copy/)).toBeNull();
  });

  it('shows the saved-copy line even with no date', () => {
    render(<Footer stale />);
    expect(screen.getByText('Project data is a saved copy; GitHub could not be reached.')).toBeTruthy();
  });
});
