/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import { fileURLToPath } from 'node:url';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  resolve: {
    // tests/web/** lives outside this package; resolve its bare imports from this package's node_modules.
    alias: [
      {
        find: /^(react|react-dom|react-router-dom|@testing-library\/react|vitest-axe)(\/.*)?$/,
        replacement: `${fileURLToPath(new URL('./node_modules', import.meta.url))}/$1$2`,
      },
    ],
  },
  server: {
    fs: { allow: ['../..'] },
    proxy: { '/api': { target: 'http://localhost:5145', changeOrigin: true } },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    css: false,
    include: ['src/**/*.test.{ts,tsx}', '../../tests/web/**/*.spec.{ts,tsx}'],
    coverage: {
      provider: 'v8',
      reporter: ['text', 'text-summary', 'lcov'],
      include: ['src/**/*.{ts,tsx}'],
      exclude: ['src/**/*.test.{ts,tsx}', 'src/test/**', 'src/vite-env.d.ts', 'src/main.tsx'],
    },
  },
});
