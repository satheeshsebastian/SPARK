import { defineConfig } from 'vitest/config';
import { fileURLToPath } from 'node:url';
import react from '@vitejs/plugin-react';

// Single React instance: runtime/testing libs always resolve from the app's node_modules (src/web).
const appModules = fileURLToPath(new URL('../../src/web/node_modules', import.meta.url));

export default defineConfig({
  root: fileURLToPath(new URL('.', import.meta.url)),
  plugins: [react()],
  resolve: {
    alias: [
      {
        find: /^(react|react-dom|react-router-dom|react-router|@testing-library\/react)(\/.*)?$/,
        replacement: `${appModules}/$1$2`,
      },
    ],
  },
  server: { fs: { allow: ['../..'] } },
  test: {
    environment: 'jsdom',
    globals: true,
    css: false,
    include: ['**/*.spec.{ts,tsx}'],
    exclude: ['node_modules/**'],
  },
});
