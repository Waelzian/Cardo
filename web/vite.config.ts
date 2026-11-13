import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': { target: 'http://localhost:5080', changeOrigin: false },
      '/health': { target: 'http://localhost:5080', changeOrigin: false },
    },
  },
  build: {
    outDir: '../src/Mc609.Host/wwwroot',
    emptyOutDir: true,
  },
});
