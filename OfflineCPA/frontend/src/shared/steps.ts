import type { Route, RouteSection } from './route';

/** Every route of one section, in menu order: the one list the shell step pills and the step text both read. */
export function flowOf(routes: readonly Route[], section: RouteSection): Route[] {
  return [...routes]
    .sort((a, b) => a.order - b.order)
    .filter((route) => route.section === section);
}

/** Where one screen sits in its section's flow. Null when the route list does not hold that path. */
export function stepPlace(routes: readonly Route[], path: string): { position: number; total: number } | null {
  const section = routes.find((route) => route.path === path)?.section;
  if (!section) return null;
  const flow = flowOf(routes, section);
  const index = flow.findIndex((route) => route.path === path);
  return index < 0 ? null : { position: index + 1, total: flow.length };
}
