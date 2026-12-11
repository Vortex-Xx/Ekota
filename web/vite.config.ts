import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Dev: Vite on :5173 proxies API + SignalR to the Ekota API on :5080.
// Build: output goes into the API's wwwroot so one process serves everything.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5080',
      '/hubs': { target: 'http://localhost:5080', ws: true },
    },
  },
  build: {
    outDir: '../src/Ekota.Api/wwwroot',
    emptyOutDir: true,
  },
})
