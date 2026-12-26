import { defineConfig } from 'vitest/config';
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
  },
  // Test component và hook (cần trình duyệt giả lập). Hàm thuần vẫn dùng node --test trong tests/*.test.js.
  test: {
    environment: 'jsdom',
    setupFiles: ['tests/vitest/setup.js'],
    include: ['tests/vitest/**/*.test.{js,jsx}']
  }
});
