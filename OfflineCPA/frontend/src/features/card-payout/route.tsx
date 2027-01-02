import type { Route } from '../../shared/route';
import { ReportsIcon } from '../../shared/icons';
import { CardPayoutScreen } from './CardPayoutScreen';

export const route: Route = {
  path: '/card-payout',
  label: 'Split a card payout',
  order: 77,
  section: 'main',
  icon: ReportsIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: CardPayoutScreen,
};
