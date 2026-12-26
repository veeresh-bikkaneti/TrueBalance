import { describe, expect, it } from 'vitest';

/**
 * Guards the WCAG contrast of app-theme text tokens (BG-015) and of the paper preview
 * and file tags that ride on those tokens (BG-016).
 */

// Vitest replaces CSS imports with an empty module, so theme.css is read from disk.
// Node's file system is reached through process.getBuiltinModule because the frontend has no
// @types/node, and a plain `import 'node:fs'` would fail the TypeScript build.
type NodeFileSystem = { readFileSync: (path: string, encoding: 'utf8') => string };
type NodeRuntime = { cwd: () => string; getBuiltinModule: (id: string) => unknown };

const nodeRuntime = (globalThis as unknown as { process?: NodeRuntime }).process;

function readThemeStylesheet(): string {
  const fileSystem = nodeRuntime?.getBuiltinModule('node:fs') as NodeFileSystem | undefined;
  const root = nodeRuntime?.cwd();
  if (fileSystem === undefined || root === undefined) {
    throw new Error('theme.css is read from disk, so these tests need Node through Vitest');
  }
  return fileSystem.readFileSync(`${root}/src/shared/theme.css`, 'utf8');
}

type Tokens = Record<string, string>;

// Bodies of the top level rule blocks in the stylesheet, braces balanced so a nested block
// (the dark theme inside its media query) stays in one piece.
function ruleBlocks(css: string): string[] {
  const blocks: string[] = [];
  let index = 0;
  while (index < css.length) {
    const open = css.indexOf('{', index);
    if (open === -1) break;
    let depth = 0;
    let close = open;
    for (; close < css.length; close += 1) {
      if (css[close] === '{') depth += 1;
      else if (css[close] === '}') {
        depth -= 1;
        if (depth === 0) break;
      }
    }
    blocks.push(css.slice(open + 1, close));
    index = close + 1;
  }
  return blocks;
}

// Custom property values out of one block, keyed without the leading dashes.
function declarations(block: string): Tokens {
  const tokens: Tokens = {};
  const pattern = /(--[\w-]+)\s*:\s*([^;{}]+);/g;
  for (let match = pattern.exec(block); match !== null; match = pattern.exec(block)) {
    tokens[match[1].replace(/^--/, '')] = match[2].trim();
  }
  return tokens;
}

function channels(hex: string): [number, number, number] {
  const value = hex.trim().replace('#', '');
  const full = value.length === 3 ? value.split('').map((c) => c + c).join('') : value;
  expect(full, `${hex} should be a six digit hex color`).toMatch(/^[0-9a-fA-F]{6}$/);
  return [0, 2, 4].map((i) => parseInt(full.slice(i, i + 2), 16)) as [number, number, number];
}

// WCAG 2.1 relative luminance.
function luminance(hex: string): number {
  const [r, g, b] = channels(hex).map((channel) => {
    const c = channel / 255;
    return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function contrastRatio(a: string, b: string): number {
  const first = luminance(a);
  const second = luminance(b);
  return (Math.max(first, second) + 0.05) / (Math.min(first, second) + 0.05);
}

const blocks = ruleBlocks(readThemeStylesheet());
const lightBlock = blocks.find((body) => /color-scheme\s*:\s*light/.test(body));
const darkBlocks = blocks.filter((body) => /color-scheme\s*:\s*dark/.test(body));

const THEMES: ReadonlyArray<{ label: string; body: string }> = [
  { label: 'light', body: lightBlock ?? '' },
  { label: 'dark (prefers-color-scheme)', body: darkBlocks[0] ?? '' },
  { label: 'dark (data-theme)', body: darkBlocks[1] ?? '' },
];

// Text token, background token, and where that pairing shows up in the app.
const PAIRS: ReadonlyArray<readonly [string, string, string]> = [
  ['muted', 'bg', 'muted copy on the page background'],
  ['muted', 'bg2', 'muted copy in a raised block'],
  ['muted', 'surface', 'muted copy in a panel'],
  ['muted', 'surface2', 'muted copy in a drop zone or vault box'],
  ['muted', 'accentSoft', 'row meta on a needs-you row'],
  ['ok', 'surface', 'the green done line'],
  ['ok', 'okSoft', 'status pill text on its green tint'],
  ['warn', 'surface', 'the amber warning line'],
  ['warn', 'warnSoft', 'status pill text on its amber tint'],
  ['bad', 'surface', 'the red error line'],
  ['bad', 'badSoft', 'status pill text on its red tint'],
  ['accent', 'surface', 'links and active labels on a panel'],
  ['accent', 'accentSoft', 'the current menu item and active chips'],
  ['accentInk', 'accent', 'the primary button and the count badge'],
  ['badInk', 'bad', 'the danger button'],
  ['ink2', 'surface', 'paper preview lines on the preview sheet'],
  ['ink2', 'surface2', 'the base file tag on its chip'],
  ['f5', 'surface2', 'the html file tag'],
];

describe('app theme contrast', () => {
  // Soft assertions, so one run lists every pair that falls short instead of only the first.
  it('keeps each text token at 4.5:1 or better on the backgrounds it sits on, in light and dark', () => {
    expect(lightBlock, 'theme.css should declare color-scheme: light').toBeDefined();
    expect(darkBlocks, 'theme.css should declare color-scheme: dark twice').toHaveLength(2);

    for (const { label, body } of THEMES) {
      const tokens = declarations(body);
      for (const [text, background, where] of PAIRS) {
        const textColor = tokens[text];
        const backgroundColor = tokens[background];
        expect.soft(textColor, `${label}: theme.css has no --${text}`).toBeDefined();
        expect.soft(backgroundColor, `${label}: theme.css has no --${background}`).toBeDefined();
        if (textColor === undefined || backgroundColor === undefined) continue;

        const ratio = contrastRatio(textColor, backgroundColor);
        expect
          .soft(
            ratio,
            `${label}: --${text} (${textColor}) on --${background} (${backgroundColor}) for ${where} is ${ratio.toFixed(2)}:1`,
          )
          .toBeGreaterThanOrEqual(4.5);
      }
    }
  });

  // BG-287: the edge of a field is what shows where to type, so it needs 3:1 (WCAG 1.4.11).
  it('keeps field borders at 3:1 or better on the backgrounds they sit on, in light and dark', () => {
    for (const { label, body } of THEMES) {
      const tokens = declarations(body);
      for (const background of ['bg', 'bg2', 'surface', 'surface2']) {
        expect.soft(tokens.field, `${label}: theme.css has no --field`).toBeDefined();
        if (tokens.field === undefined) continue;
        const ratio = contrastRatio(tokens.field, tokens[background]);
        expect.soft(ratio, `${label}: --field on --${background} is ${ratio.toFixed(2)}:1`).toBeGreaterThanOrEqual(3);
      }
    }
  });
});

it('gives every plain field the theme fill and the 3:1 field edge, so none falls back to browser grey', () => {
  const rule = readThemeStylesheet().match(/:where\(input:not[^{]*,select,textarea\)\{([^}]*)\}/)?.[1] ?? '';
  expect(rule).toContain('background:var(--surface)');
  expect(rule).toContain('border:1px solid var(--field)');
});
