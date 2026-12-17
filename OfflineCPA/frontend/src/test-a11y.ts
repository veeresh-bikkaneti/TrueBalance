import axe from 'axe-core';

/** One rule the screen broke, kept short so a failure names the rule and how many places broke it. */
export interface BrokenRule {
  id: string;
  help: string;
  nodes: number;
}

/**
 * Runs the axe accessibility rules over one rendered screen and returns what it broke.
 *
 * Only rules that apply inside the container run, so page-level rules (the title of the
 * document, the language on <html>) are left to the app shell and are not checked here.
 */
export async function brokenRules(container: HTMLElement): Promise<BrokenRule[]> {
  // jsdom lays nothing out and has no canvas, so the colour contrast rule has no pixels to
  // measure here and is off. Every other rule runs; nothing is switched off to hide a failure.
  const results = await axe.run(container, {
    rules: { 'color-contrast': { enabled: false } },
  });
  return results.violations.map((violation) => ({
    id: violation.id,
    help: violation.help,
    nodes: violation.nodes.length,
  }));
}
