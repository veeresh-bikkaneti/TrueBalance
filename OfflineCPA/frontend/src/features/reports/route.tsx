import type { Route } from '../../shared/route';
import { ReportsIcon } from '../../shared/icons';
import { ReportsScreen } from './ReportsScreen';

export const route: Route = {
  path: '/reports',
  label: 'Reports',
  order: 70,
  section: 'main',
  icon: ReportsIcon,
  footer: { networkCalls: 0, note: 'Not tax advice.' },
  component: ReportsScreen,
};
