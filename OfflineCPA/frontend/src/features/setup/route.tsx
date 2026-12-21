import type { Route } from '../../shared/route';

import { BooksIcon } from '../../shared/icons';

import { SetupScreen } from './SetupScreen';

export const route: Route = {
  path: '/setup',
  label: 'Books',
  order: 100,
  section: 'setup',
  wizard: true,
  icon: BooksIcon,
  footer: { networkCalls: 0, note: 'Not tax advice.' },
  component: SetupScreen,
};
