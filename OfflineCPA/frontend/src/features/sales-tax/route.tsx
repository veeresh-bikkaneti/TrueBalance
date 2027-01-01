import type { Route } from '../../shared/route';
import { ReportsIcon } from '../../shared/icons';
import { SalesTaxScreen } from './SalesTaxScreen';

export const route: Route = {
  path: '/sales-tax',
  label: 'Pay sales tax',
  order: 76,
  section: 'main',
  icon: ReportsIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: SalesTaxScreen,
};
