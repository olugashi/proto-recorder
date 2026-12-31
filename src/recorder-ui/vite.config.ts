import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [react()],
  build: { outDir: '../Recorder.Host/wwwroot', emptyOutDir: true },
  // The Host header stays as it is: the API accepts requests only from its own page.
  server: { proxy: { '/api': { target: 'http://127.0.0.1:5010' } } },
  test: { environment: 'jsdom', setupFiles: './src/test/setup.ts' },
});
