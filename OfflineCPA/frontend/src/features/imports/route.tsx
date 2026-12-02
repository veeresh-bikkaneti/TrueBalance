import type { Route } from '../../shared/route';
import { SortScreen } from './SortScreen';

export const route: Route = {
  path: '/imports',
  label: 'Sort and post',
  order: 50,
  step: 5,
  component: SortScreen,
};
