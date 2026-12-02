import type { Route } from '../../shared/route';
import { VaultScreen } from './VaultScreen';

export const route: Route = {
  path: '/vault',
  label: 'Lock them',
  order: 20,
  step: 2,
  footer: { networkCalls: 0 },
  component: VaultScreen,
};
