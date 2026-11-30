import type { Route } from '../../shared/route';
import { SetupScreen } from './SetupScreen';

export const route: Route = {
  path: '/setup',
  label: 'Set up books',
  order: 10,
  step: 1,
  footer: { networkCalls: 0, note: 'Not tax advice.' },
  component: SetupScreen,
};
