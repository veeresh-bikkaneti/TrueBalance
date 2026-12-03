import type { Route } from '../../shared/route';

import { ExpensesIcon } from '../../shared/icons';

import { ExpensesScreen } from './ExpensesScreen';

export const route: Route = {
  path: '/expenses',
  label: 'Expenses',
  order: 60,
  section: 'main',
  icon: ExpensesIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: ExpensesScreen,
};
