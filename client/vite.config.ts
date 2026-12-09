import { defineConfig, loadEnv } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

// loadEnv also picks up VITE_BASE from the shell, without needing @types/node for process.env.
export default defineConfig(({ mode }) => ({
  base: loadEnv(mode, '.', 'VITE_').VITE_BASE ?? '/',
  plugins: [react(), tailwindcss()],
  build: { outDir: '../api/wwwroot', emptyOutDir: true },
  server: {
    port: 5177,
    strictPort: true,
    // Proxying keeps the API same-origin, so the auth cookie needs no CORS setup
    // and no SameSite exception. changeOrigin stays false to preserve the host.
    proxy: {
      '/api': {
        target: loadEnv(mode, '.', 'VITE_').VITE_API_PROXY ?? 'http://127.0.0.1:5176',
        changeOrigin: false,
      },
    },
  },
}));
