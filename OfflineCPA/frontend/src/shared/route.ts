import type { ComponentType } from 'react';

/** Which group of the left menu a screen belongs to. */
export type RouteSection = 'main' | 'setup';

/** What the panel footer shows for a screen. Each value is optional; a missing one is hidden. */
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
  /** Text in the left menu, on the step pills and on the page heading. */
  label: string;
  /** Lower numbers come first. Leave gaps so new screens fit between. */
  order: number;
  /** 'main' screens sit at the top of the left menu; 'setup' screens sit under the "Setup" group label. */
  section: RouteSection;
  /** Inline SVG icon drawn in-repo (src/shared/icons.tsx). Strokes use currentColor. */
  icon: ComponentType;
  /** Books kinds that have this screen; missing means all of them. */
  books?: readonly string[];
  /** Optional count pill rendered inside the menu item, such as how many vendors are on file. */
  badge?: ComponentType;
  /** Footer text for this panel. */
  footer?: RouteFooter;
  /** Marks the lock screen: while the books exist but are locked, the shell opens here, whatever its order. */
  lockScreen?: boolean;
  /**
   * BG-130: a screen the setup wizard really walks. Only wizard screens are numbered ("Step N of M"),
   * listed as steps and given a Continue button, so Settings, Templates and Choose a folder stop
   * counting as steps of a flow they are not part of. The approved mockup
   * (docs/mockups/setup-wizard.html) walks two: the books and the lock.
   */
  wizard?: boolean;
  /** Gets every route, already sorted, in case the screen wants to list them. */
  component: ComponentType<{ routes: readonly Route[] }>;
}
