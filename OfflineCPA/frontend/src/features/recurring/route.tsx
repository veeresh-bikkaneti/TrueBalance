import type { Route } from '../../shared/route';
import { RecurringIcon } from '../../shared/icons';
import { RecurringScreen } from './RecurringScreen';

export const route: Route = {
  path: '/recurring',
  label: 'Rules and repeating entries',
  order: 65,
  section: 'main',
  icon: RecurringIcon,
  footer: { networkCalls: 0, note: 'Recordkeeping support only; not tax advice.' },
  component: RecurringScreen,
};
