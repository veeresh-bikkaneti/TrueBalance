import type { Route } from '../../shared/route';
import { VendorsScreen } from './VendorsScreen';

export const route: Route = {
  path: '/vendors',
  label: '1099 vendors',
  order: 60,
  step: 6,
  footer: { networkCalls: 0 },
  component: VendorsScreen,
};
