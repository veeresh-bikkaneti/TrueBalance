import type { Route } from '../../shared/route';

import { FolderIcon, ShieldIcon } from '../../shared/icons';

import { FolderScreen } from './FolderScreen';

import { PrivacyScreen } from './PrivacyScreen';

export const routes: readonly Route[] = [
  {
    path: '/intake',
    label: 'Choose a folder',
    order: 10,
    section: 'main',
    icon: FolderIcon,
    component: FolderScreen,
  },
  {
    path: '/privacy',
    label: 'Privacy check',
    order: 20,
    section: 'main',
    icon: ShieldIcon,
    footer: { note: 'No AI, no internet. Masking runs on this PC' },
    component: PrivacyScreen,
  },
];
