import type { Route } from '../../shared/route';

import { HomeIcon } from '../../shared/icons';

import { Home } from './Home';

export const route: Route = { path: '/', label: 'Home', order: 0, section: 'main', icon: HomeIcon, component: Home };
