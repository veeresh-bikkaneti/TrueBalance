import type { Route } from '../../shared/route';
import { ChartIcon } from '../../shared/icons';
import { ReconcileScreen } from './ReconcileScreen';

export const route: Route = {
  path: '/reconcile',
  label: 'Reconcile',
  order: 36,
  section: 'main',
  icon: ChartIcon,
  footer: { networkCalls: 0, note: 'Nothing leaves this PC.' },
  component: ReconcileScreen,
};
