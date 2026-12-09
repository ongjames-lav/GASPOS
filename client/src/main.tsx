import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { BASE } from './paths';
// Fonts ship with the app, so the icons and type never depend on a connection.
import '@fontsource-variable/overpass';
import '@fontsource-variable/playfair-display';
import '@fontsource-variable/material-symbols-outlined/fill.css';
import './theme.css';

const container = document.getElementById('root');
if (!container) throw new Error('Root element missing from index.html');

createRoot(container).render(
  <StrictMode>
    <App />
  </StrictMode>,
);

// The catalogue used to be cached in localStorage by hand; the service worker does it now.
try {
  for (const key of Object.keys(localStorage)) if (key.startsWith('ilaw.cache:')) localStorage.removeItem(key);
} catch {
  // Blocked storage: nothing to clean.
}

// Production builds only: in dev a service worker would serve stale modules over Vite's hot reload.
if (import.meta.env.PROD && 'serviceWorker' in navigator) {
  window.addEventListener('load', () => {
    navigator.serviceWorker.register(`${BASE}sw.js`, { scope: BASE }).catch(() => {
      // The app works without it; only offline start-up is lost.
    });
  });
}
