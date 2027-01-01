import type { Route } from '../../shared/route';
import { ReportsIcon } from '../../shared/icons';
import { LoanPaymentScreen } from './LoanPaymentScreen';

export const route: Route = {
  path: '/loan-payment',
  label: 'Loan or card payment',
  order: 78,
  section: 'main',
  icon: ReportsIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: LoanPaymentScreen,
};
