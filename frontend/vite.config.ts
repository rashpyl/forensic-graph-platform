import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import vueDevTools from 'vite-plugin-vue-devtools'

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    vue(),
    vueDevTools(),
  ],
  server: {
    // Same-origin in development: the browser talks only to Vite, which forwards
    // /api to the backend. This mirrors a production reverse proxy and keeps the
    // session cookie first-party.
    proxy: {
      '/api': {
        target: 'http://localhost:8080',
        changeOrigin: false,
      },
    },
  },
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url))
    },
  },
  build: {
    // The Graph page chunk is mostly Cytoscape (~580 kB minified). It is loaded lazily,
    // only when the graph is opened, so it does not slow down the rest of the app.
    chunkSizeWarningLimit: 700,
  },
})
