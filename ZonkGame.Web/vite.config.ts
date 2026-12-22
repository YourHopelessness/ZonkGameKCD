import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// The browser sees one address, so the services need no CORS.
// The same paths are proxied by nginx.conf in docker
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/Play': process.env.ZONK_API ?? 'http://localhost:5218',
      '/auth': process.env.ZONK_AUTH ?? 'http://localhost:5093',
    },
  },
})
