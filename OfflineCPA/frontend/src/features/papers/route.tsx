import type { Route } from '../../shared/route';
import { InboxIcon } from '../../shared/icons';
import { PapersScreen } from './PapersScreen';
import { PapersBadge } from './PapersBadge';

export const route: Route = {
  path: '/papers',
  label: 'Paper inbox',
  order: 40,
  section: 'main',
  icon: InboxIcon,
  badge: PapersBadge,
  footer: { networkCalls: 0, note: 'Nothing leaves this PC.' },
  component: PapersScreen,
};
