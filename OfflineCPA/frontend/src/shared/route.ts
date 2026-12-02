import type { ComponentType } from 'react';

/** What the sheet footer shows for a screen. Each value is optional; a missing one is hidden. */
export interface RouteFooter {
  /** Shown as "Network calls: N". The screen passes its own count. */
  networkCalls?: number;
  /** A third note, such as "Not tax advice." */
  note?: string;
}

/** One screen. Each feature exports one of these from `features/<name>/route.tsx`. */
export interface Route {
  /** Hash path, such as `/` or `/setup`. */
  path: string;
  /** Text in the nav and on the path. */
  label: string;
  /** Lower numbers come first. Leave gaps so new screens fit between. */
  order: number;
  /** Position on the six-step path (1 to 6). A screen with no step stays off the path. */
  step?: number;
  /** Footer text for this sheet. */
  footer?: RouteFooter;
  /** Gets every route, already sorted, in case the screen wants to list them. */
  component: ComponentType<{ routes: readonly Route[] }>;
}
