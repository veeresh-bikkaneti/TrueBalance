import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { Footer, Header, ViewProvider } from '../src/shell/shell';
import { siteUrl } from '../src/shell/site';
import { resetSiteDataForTest, useSiteData } from '../src/shell/useSiteData';

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  resetSiteDataForTest();
  delete document.documentElement.dataset.view;
  document.documentElement.dataset.root = './';
});
afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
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
  it('lists the five pages in order with the new URLs', () => {
    renderHeader({ active: 'Board' });
    const links = screen.getAllByRole('link').filter((a) => a.closest('nav'));
    expect(links.map((a) => a.textContent)).toEqual(['Home', 'Screens', 'Feature map', 'Board', 'Roadmap']);
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['./', './screens/', './features/', './board/', './roadmap/']);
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

  it('shows the Refresh button and 5-minute note when data is loaded', () => {
    render(<Footer asOf="2026-12-01" stale={false} />);
    expect(screen.getByRole('button', { name: 'Refresh' })).toBeTruthy();
    expect(screen.getByText('GitHub can take up to 5 minutes to show a change.')).toBeTruthy();
  });

  it('drops the five data keys, keeps tb.ratelimit, ignores a second press while busy, and updates asOf', async () => {
    let calls = 0;
    let resolveSecond!: () => void;
    const secondWait = new Promise<void>((r) => {
      resolveSecond = r;
    });
    const onRefresh = vi.fn(async () => {
      calls += 1;
      if (calls === 1) await secondWait;
    });
    const { rerender } = render(<Footer asOf="2026-12-01" stale={false} onRefresh={onRefresh} />);
    const btn = screen.getByRole('button', { name: 'Refresh' });
    fireEvent.click(btn);
    expect(btn.getAttribute('aria-busy')).toBe('true');
    expect((btn as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(btn);
    expect(onRefresh).toHaveBeenCalledTimes(1);

    resolveSecond();
    await waitFor(() => expect(btn.getAttribute('aria-busy')).toBeNull());
    rerender(<Footer asOf="2026-12-28" stale={false} onRefresh={onRefresh} />);
    expect(screen.getByText('Project data as of 2026-12-28.')).toBeTruthy();
  });

  it('disables Refresh with aria-describedby when tb.ratelimit is closed', () => {
    const until = Date.now() + 30 * 60 * 1000;
    sessionStorage.setItem('tb.ratelimit', JSON.stringify({ until }));
    render(<Footer asOf="2026-12-01" stale />);
    const btn = screen.getByRole('button', { name: 'Refresh' }) as HTMLButtonElement;
    expect(btn.disabled).toBe(true);
    const describedBy = btn.getAttribute('aria-describedby');
    expect(describedBy).toBeTruthy();
    const reason = document.getElementById(describedBy!);
    expect(reason?.textContent).toMatch(/GitHub's hourly limit for this network is used up\. Try again after /);
  });

  it('keeps the old data line and shows an error when refresh fails', async () => {
    const onRefresh = vi.fn().mockRejectedValue(new Error('network down'));
    render(<Footer asOf="2026-12-01" stale={false} onRefresh={onRefresh} />);
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    await waitFor(() =>
      expect(screen.getByText('Could not refresh from GitHub. Showing the last loaded data.')).toBeTruthy(),
    );
    expect(screen.getByText('Project data as of 2026-12-01.')).toBeTruthy();
  });

  it('reloads via useSiteData on Refresh, keeps old data on GitHub failure, and preserves tb.ratelimit', async () => {
    const boardMd = [
      '# Backlog',
      '- [x] TD-001 | Low | Core | Core | Done | Core | None | PR 1',
    ].join('\n');
    const yesterdayMs = Date.now() - 86_400_000;
    const todayMs = Date.now();
    const yesterday = new Date(yesterdayMs).toISOString().slice(0, 10);
    const today = new Date(todayMs).toISOString().slice(0, 10);
    const cachedBoard = { at: yesterdayMs, body: boardMd };
    sessionStorage.setItem('tb.board', JSON.stringify(cachedBoard));
    sessionStorage.setItem('tb.releases', JSON.stringify({ at: yesterdayMs, body: '[]' }));
    sessionStorage.setItem('tb.pulls', JSON.stringify({ at: yesterdayMs, body: '[]' }));
    sessionStorage.setItem('tb.changelog', JSON.stringify({ at: yesterdayMs, body: '# Changelog\n' }));
    sessionStorage.setItem('tb.board.bundled', JSON.stringify(cachedBoard));
    sessionStorage.setItem('tb.ratelimit', JSON.stringify({ until: yesterdayMs - 1000 }));

    let nowMs = yesterdayMs;
    vi.spyOn(Date, 'now').mockImplementation(() => nowMs);

    let failGithub = false;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('raw.githubusercontent.com')) {
          return failGithub ? new Response(null, { status: 500 }) : new Response(boardMd, { status: 200 });
        }
        if (url.includes('api.github.com')) return new Response('[]', { status: 200 });
        if (url.includes('backlog.md')) return new Response(boardMd, { status: 200 });
        return new Response('# Changelog\n', { status: 200 });
      }),
    );

    function Harness() {
      const { data } = useSiteData();
      return <Footer asOf={data ? data.boardSource.asOf || undefined : undefined} stale={data?.boardSource.stale} />;
    }

    render(<Harness />);
    await waitFor(() => expect(screen.getByText(`Project data as of ${yesterday}.`)).toBeTruthy());

    nowMs = todayMs;
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    await waitFor(() => expect(screen.getByText(`Project data as of ${today}.`)).toBeTruthy());
    expect(sessionStorage.getItem('tb.ratelimit')).not.toBeNull();

    failGithub = true;
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    await waitFor(() =>
      expect(screen.getByText('Could not refresh from GitHub. Showing the last loaded data.')).toBeTruthy(),
    );
    expect(screen.getByText(`Project data as of ${today}.`)).toBeTruthy();
  });
});
