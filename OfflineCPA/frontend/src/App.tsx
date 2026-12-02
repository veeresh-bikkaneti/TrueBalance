import type { Route } from './shared/route';
import { Shell } from './shell/Shell';

// A feature exports `route` or `routes`, so steps 3 and 4 can share one folder.
type FeatureModule = { route?: Route; routes?: readonly Route[] };

const found = import.meta.glob<FeatureModule>('./features/*/route.tsx', { eager: true });
const routes = Object.values(found).flatMap((feature) =>
  feature.routes ?? (feature.route ? [feature.route] : []));

function App() {
  return <Shell routes={routes} />;
}

export default App;
