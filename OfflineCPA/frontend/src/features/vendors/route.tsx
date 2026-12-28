import type { Route } from '../../shared/route';

import { VendorsIcon } from '../../shared/icons';

import { VendorsBadge } from './VendorsBadge';

import { VendorsScreen } from './VendorsScreen';

export const route: Route = {
  path: '/vendors',
  label: '1099 vendors',
  order: 90,
  section: 'main',
  books: ['sole-proprietor', 's-corporation'],
  icon: VendorsIcon,
  badge: VendorsBadge,
  footer: { networkCalls: 0 },
  component: VendorsScreen,
};
