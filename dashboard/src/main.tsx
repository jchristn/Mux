import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { configureClient } from './api';
import { i18next, initI18n } from './i18n/runtime';
import { App } from './App';
import './styles/index.css';
import './styles/v3.css';
import './styles/mux.css';
import './styles/chat.css';
import './styles/config.css';
import './styles/observe.css';
import './styles/system.css';
import './styles/workspace.css';

initI18n();
configureClient({ getLocale: () => i18next.language });

// After an upgrade, a tab still running the previous build asks for chunk files that no longer exist. Reload once to
// pick up the new build; the timestamp guard stops a reload loop if the chunk is missing for another reason.
window.addEventListener('vite:preloadError', (event) => {
  try {
    const last = Number(sessionStorage.getItem('mux.dashboard.staleReload') ?? '0');
    if (Date.now() - last < 30_000) return;
    sessionStorage.setItem('mux.dashboard.staleReload', String(Date.now()));
  } catch {
    return;
  }
  event.preventDefault();
  window.location.reload();
});

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
