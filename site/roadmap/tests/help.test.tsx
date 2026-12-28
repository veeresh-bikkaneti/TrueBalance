// @vitest-environment jsdom
import { cleanup, render } from '@testing-library/react';
import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { HelpPage } from '../src/pages/help';

// The app's articles are the one source. Every file there must show up on the site's Help page.
const content = resolve(process.cwd(), '../../OfflineCPA/frontend/src/features/help/content');
const plain = (markdown: string) => markdown.replace(/\[([^\]]+)\]\([^)]*\)/g, '$1').replace(/\*\*|`/g, '');

afterEach(cleanup);

describe('the Help page', () => {
  it('prints every line of every app article', () => {
    const { container } = render(<HelpPage />);
    const page = container.textContent ?? '';
    const files = readdirSync(content).filter((file) => file.endsWith('.md'));
    expect(files.length).toBeGreaterThan(0);
    for (const file of files) {
      const lines = readFileSync(resolve(content, file), 'utf8').split(/\r?\n/);
      for (const line of lines) {
        if (line.startsWith('```')) continue;
        const words = plain(line.replace(/^(#+ |- |\d+\. )/, '')).trim();
        expect(page, `${file}: ${words}`).toContain(words);
      }
    }
    expect(page).not.toMatch(/\*\*|```|\]\(/);
  });
});
