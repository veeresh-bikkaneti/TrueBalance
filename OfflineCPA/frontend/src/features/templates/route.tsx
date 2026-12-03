import type { Route } from '../../shared/route';
import { TemplateIcon } from '../../shared/icons';
import { TemplatesScreen } from './TemplatesScreen';

export const route: Route = {
  path: '/templates',
  label: 'Templates',
  order: 150,
  section: 'setup',
  icon: TemplateIcon,
  footer: { networkCalls: 0, note: 'Saved on this PC only.' },
  component: TemplatesScreen,
};
