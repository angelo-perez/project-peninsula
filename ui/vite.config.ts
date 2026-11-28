import { defineConfig } from 'vite';

export default defineConfig({
  // Relative asset URLs so the build works from the WebView2 virtual host as well as the dev server.
  base: './',
  server: { port: 5173, strictPort: true },
  build: { outDir: 'dist', target: 'es2022', sourcemap: true },
  test: { environment: 'node', include: ['src/**/*.test.ts'] },
});
