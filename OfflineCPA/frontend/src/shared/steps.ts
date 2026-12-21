import type { Route, RouteSection } from './route';

/** Every route of one section, in menu order: the one list the shell step pills and the step text both read. */
export function flowOf(routes: readonly Route[], section: RouteSection): Route[] {
  return [...routes]
    .sort((a, b) => a.order - b.order)
    .filter((route) => route.section === section);
}

/**
 * BG-130: the steps of the wizard, not of the menu section. Every screen the setup walks is marked
 * `wizard` on its route, so one number describes the flow: the step text, the step pills and the
 * Continue button all read this list and cannot disagree.
 */
export function wizardFlowOf(routes: readonly Route[], section: RouteSection): Route[] {
  return flowOf(routes, section).filter((route) => route.wizard === true);
}

/** Where one screen sits in its section's wizard. Null when the screen is not a wizard step. */
export function stepPlace(routes: readonly Route[], path: string): { position: number; total: number } | null {
  const section = routes.find((route) => route.path === path)?.section;
  if (!section) return null;
  const flow = wizardFlowOf(routes, section);
  const index = flow.findIndex((route) => route.path === path);
  return index < 0 ? null : { position: index + 1, total: flow.length };
}
