import '@fontsource/fraunces/latin-500.css';
import '@fontsource/fraunces/latin-600.css';
import '@fontsource/geist/latin-400.css';
import '@fontsource/geist/latin-700.css';
import '@fontsource/geist-mono/latin-700.css';
import './styles.css';
import './road.css';
import './shell/shell.css';
import { createRoot } from 'react-dom/client';
import { ViewProvider } from './shell/shell';
import { RoadPage } from './pages/road';

const root = document.getElementById('root');
if (!root) throw new Error('no root element');
createRoot(root).render(
  <ViewProvider>
    <RoadPage />
  </ViewProvider>,
);
