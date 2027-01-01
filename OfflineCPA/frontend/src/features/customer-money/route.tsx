import type { Route } from '../../shared/route';
import { ReportsIcon } from '../../shared/icons';
import { CustomerMoneyScreen } from './CustomerMoneyScreen';

export const route: Route = {
  path: '/customer-money',
  label: 'Bounced payments and refunds',
  order: 79,
  section: 'main',
  icon: ReportsIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: CustomerMoneyScreen,
};
