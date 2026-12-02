import type { Route } from '../../shared/route';
import { FolderScreen } from './FolderScreen';
import { PrivacyScreen } from './PrivacyScreen';

export const routes: readonly Route[] = [
  {
    path: '/intake',
    label: 'Choose a folder',
    order: 30,
    step: 3,
    component: FolderScreen,
  },
  {
    path: '/privacy',
    label: 'Privacy check',
    order: 40,
    step: 4,
    footer: { note: 'No AI, no internet. Masking runs on this PC' },
    component: PrivacyScreen,
  },
];
