import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 3000,
    open: true,
    // Mọi request /api/... được chuyển sang backend (dotnet run, cổng 5080) nên không cần cấu hình CORS.
    proxy: {
      '/api': 'http://localhost:5080'
    }
  }
});
