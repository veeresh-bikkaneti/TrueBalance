import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { FolderScreen } from './FolderScreen';
import { clearRememberedUploads, rememberedUploads } from './handoff';

const routes: Route[] = [
  { path: '/vault', label: 'Lock them', order: 20, section: 'setup', icon: () => null, component: () => null },
];

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
  clearRememberedUploads();
});

describe('FolderScreen', () => {
  it('claims only the paper types this step truly reads, and no tax forms', () => {
    vi.stubGlobal('showDirectoryPicker', () => new Promise(() => {}));

    render(<FolderScreen routes={routes} />);

    expect(screen.getByText('Choose the folder where your papers are')).toBeTruthy();
    expect(screen.getByText(/Put your bank and card statements in one folder/)).toBeTruthy();
    expect(screen.getByText('Reads CSV, OFX and QFX statements, and PDF statements.')).toBeTruthy();
    // The Paper inbox turns tax forms away, so the folder step never promises them.
    expect(document.body.textContent).not.toMatch(/W-2|W-9/);
  });

  it('takes its step number from the route list instead of typed text', () => {
    const list: Route[] = [
      { path: '/intake', label: 'Choose a folder', order: 10, section: 'main', icon: () => null, component: () => null },
      { path: '/privacy', label: 'Privacy check', order: 20, section: 'main', icon: () => null, component: () => null },
    ];

    render(<FolderScreen routes={list} />);

    expect(screen.getByText('Step 1 of 2')).toBeTruthy();
    // Nothing is typed by hand, so the old "of 6" count cannot come back.
    expect(screen.queryByText(/of 6$/)).toBeNull();
  });

  it('uses the files state when there is no folder picker, skips types it cannot read, and still sends the rest', async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ id: 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee' }));
    vi.stubGlobal('fetch', fetchMock);

    render(<FolderScreen routes={routes} />);

    expect(screen.getByRole('heading', { name: 'Pick your files' })).toBeTruthy();
    const csv = new File(['date,description,amount'], 'stmt.csv', { type: 'text/csv' });
    const png = new File(['x'], 'pic.png', { type: 'image/png' });
    fireEvent.change(screen.getByLabelText('Pick again'), { target: { files: [csv, png] } });

    expect(screen.getByText('skipped')).toBeTruthy();
    expect(screen.getByText('1 of 2 files can be read.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Run the privacy check on 1 file' }));

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1));
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/upload');
    expect(init.body).toBeInstanceOf(FormData);
    const sent = (init.body as FormData).get('file');
    expect(sent).toBeInstanceOf(File);
    expect((sent as File).name).toBe('stmt.csv');
    expect(window.location.hash).toBe('#/privacy');
    expect(window.location.hash).not.toContain('stmt');
    expect(rememberedUploads()).toEqual(['aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee']);
  });

  it('shows a failed file and still sends the others', async () => {
    let calls = 0;
    const fetchMock = vi.fn().mockImplementation(async () => {
      calls += 1;
      if (calls === 1) return json({ error: 'Unlock the books first.' }, 400);
      return json({ id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb' });
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<FolderScreen routes={routes} />);
    const first = new File(['a'], 'first.csv', { type: 'text/csv' });
    const second = new File(['b'], 'second.csv', { type: 'text/csv' });
    fireEvent.change(screen.getByLabelText('Pick again'), { target: { files: [first, second] } });
    fireEvent.click(screen.getByRole('button', { name: 'Run the privacy check on 2 files' }));

    expect(await screen.findByText(/Unlock the books first\./)).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Go to Lock them' }).getAttribute('href')).toBe('#/vault');
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
    expect(window.location.hash).not.toBe('#/privacy');
    expect(rememberedUploads()).toEqual(['bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb']);
    expect(screen.getByRole('link', { name: 'Continue to the privacy check' }).getAttribute('href')).toBe('#/privacy');
  });
});
