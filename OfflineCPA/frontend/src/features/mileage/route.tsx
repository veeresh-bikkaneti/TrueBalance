import type { Route } from '../../shared/route';

import { MileageIcon } from '../../shared/icons';

import { MileageScreen } from './MileageScreen';

export const route: Route = {
  path: '/mileage',
  label: 'Mileage log',
  order: 50,
  section: 'main',
  icon: MileageIcon,
  footer: { networkCalls: 0, note: 'A record for your tax preparer. Business miles reach Schedule C line 9 at the IRS standard rate.' },
  component: MileageScreen,
};
