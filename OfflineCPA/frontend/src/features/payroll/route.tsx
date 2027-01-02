import type { Route } from '../../shared/route';
import { ReportsIcon } from '../../shared/icons';
import { PayrollScreen } from './PayrollScreen';

export const route: Route = {
  path: '/payroll',
  label: 'Payroll year-end and payroll taxes',
  order: 79,
  section: 'main',
  icon: ReportsIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: PayrollScreen,
};
