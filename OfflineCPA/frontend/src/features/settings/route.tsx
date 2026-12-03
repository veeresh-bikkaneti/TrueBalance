import type { Route } from '../../shared/route';

import { SettingsIcon } from '../../shared/icons';

import { SettingsScreen } from './SettingsScreen';

export const route: Route = {
  path: '/settings',
  label: 'Settings',
  order: 300,
  section: 'setup',
  icon: SettingsIcon,
  footer: { networkCalls: 0 },
  component: SettingsScreen,
};
