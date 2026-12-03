import type { Route } from '../../shared/route';

import { LockIcon } from '../../shared/icons';

import { VaultScreen } from './VaultScreen';

export const route: Route = {
  path: '/vault',
  label: 'Lock and privacy',
  order: 200,
  section: 'setup',
  icon: LockIcon,
  lockScreen: true,
  footer: { networkCalls: 0 },
  component: VaultScreen,
};
