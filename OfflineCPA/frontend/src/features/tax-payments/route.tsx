import type { Route } from '../../shared/route';
import { ReportsIcon } from '../../shared/icons';
import { TaxPaymentsScreen } from './TaxPaymentsScreen';

export const route: Route = {
  path: '/estimated-tax',
  label: 'Estimated tax payments',
  order: 75,
  section: 'main',
  icon: ReportsIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: TaxPaymentsScreen,
};
