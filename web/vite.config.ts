import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const api = { target: 'https://localhost:7180', secure: false, changeOrigin: true }

export default defineConfig({
  plugins: [react(), tailwindcss()],
  // The API serves the built app, so the cookie and the screens share one address.
  build: { outDir: '../src/Mowared.Api/wwwroot', emptyOutDir: true },
  server: { proxy: { '/api': api } },
})
