import type { Route } from '../../shared/route';

import { LedgerIcon } from '../../shared/icons';

import { LedgerBadge } from './LedgerBadge';

import { SortScreen } from './SortScreen';

export const route: Route = {
  path: '/imports',
  label: 'Sort and post',
  order: 30,
  section: 'main',
  icon: LedgerIcon,
  badge: LedgerBadge,
  component: SortScreen,
};
