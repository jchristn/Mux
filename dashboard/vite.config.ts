import { defineConfig } from 'vitest/config';
import { fileURLToPath } from 'node:url';
import react from '@vitejs/plugin-react';

// The built dashboard is embedded in Mux.Server and served at /dashboard, directly (http://127.0.0.1:8710/dashboard)
// or behind the Mux Cloud relay (/m/{machineId}/dashboard). Asset URLs are relative (`base: './'`) and the server
// writes a <base href> and the relay base path into index.html, so one build works under every prefix.
// The dev server proxies the API and the WebSocket to a running `mux serve` (MUX_DEV_SERVER, default port 8710).
const target = process.env.MUX_DEV_SERVER ?? 'http://127.0.0.1:8710';

export default defineConfig({
  base: './',
  plugins: [react()],
  resolve: {
    // @mux/sdk is a file: dependency on sdk/typescript; the dashboard compiles its TypeScript source directly.
    alias: { '@mux/sdk/rest': fileURLToPath(new URL('../sdk/typescript/src/rest/index.ts', import.meta.url)) },
  },
  server: {
    host: '127.0.0.1',
    port: 5174,
    proxy: {
      // The server checks Host and Origin (DNS rebinding and CSRF), so the dev proxy presents the target's own.
      '/v3.0': {
        target,
        changeOrigin: true,
        ws: true,
        configure: (proxy) => {
          proxy.on('proxyReq', (req) => req.setHeader('origin', target));
          proxy.on('proxyReqWs', (req) => req.setHeader('origin', target));
        },
      },
      '/openapi.json': { target, changeOrigin: true },
    },
  },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    sourcemap: false,
    assetsDir: 'assets',
  },
  test: {
    environment: 'jsdom',
    include: ['src/**/*.test.ts', 'src/**/*.test.tsx', 'eslint-rules/**/*.test.js', 'scripts/**/*.test.mjs'],
  },
});
