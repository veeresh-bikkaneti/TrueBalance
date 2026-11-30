/** The six fixed steps of the path. A feature with a matching `step` fills its slot. */
export interface PathStep {
  n: number;
  label: string;
  small: string;
}

export const PATH_STEPS: readonly PathStep[] = [
  { n: 1, label: 'Set up books', small: "Who they're for" },
  { n: 2, label: 'Lock them', small: 'Your passphrase' },
  { n: 3, label: 'Choose a folder', small: 'Where your papers are' },
  { n: 4, label: 'Privacy check', small: 'Find and mask' },
  { n: 5, label: 'Sort and post', small: 'Pick categories' },
  { n: 6, label: '1099 vendors', small: 'From your W-9s' },
];
