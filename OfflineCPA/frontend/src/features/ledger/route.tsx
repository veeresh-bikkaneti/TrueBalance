import type { Route } from '../../shared/route';
import { ChartIcon } from '../../shared/icons';
import { LedgerScreen } from './LedgerScreen';

export const route: Route = {
  path: '/ledger',
  label: 'Ledger',
  order: 35,
  section: 'main',
  icon: ChartIcon,
  footer: { networkCalls: 0 },
  component: LedgerScreen,
};
