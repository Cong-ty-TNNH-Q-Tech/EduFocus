import { resolve } from 'node:path';
import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

function seoCanonicalLinksPlugin(): Plugin {
  return {
    name: 'edufocus-seo-canonical-links',
    transformIndexHtml: {
      order: 'post',
      handler(html, ctx) {
        const isEnglish = ctx.filename.replace(/\\/g, '/').endsWith('/en/index.html');
        const canonicalHref = isEnglish ? '/en/' : '/';
        const links = [
          `<link rel="canonical" href="${canonicalHref}" />`,
          '<link rel="alternate" hreflang="vi" href="/" />',
          '<link rel="alternate" hreflang="en" href="/en/" />',
          '<link rel="alternate" hreflang="x-default" href="/" />',
        ].join('\n  ');
        return html.replace('<!--seo-links-->', links);
      },
    },
  };
}

const rootDir = import.meta.dirname;

export default defineConfig(({ isSsrBuild }) => ({
  plugins: [react(), tailwindcss(), seoCanonicalLinksPlugin()],
  build: isSsrBuild
    ? {
        target: 'node22',
        rollupOptions: {
          input: resolve(rootDir, 'src/entry-server.tsx'),
        },
      }
    : {
        target: 'es2022',
        cssCodeSplit: false,
        rollupOptions: {
          input: {
            main: resolve(rootDir, 'index.html'),
            en: resolve(rootDir, 'en/index.html'),
          },
          output: {
            entryFileNames: 'assets/[name]-[hash].js',
            chunkFileNames: 'assets/[name]-[hash].js',
            assetFileNames: (assetInfo) => {
              if (assetInfo.names?.some((name) => name.endsWith('.css'))) {
                return 'assets/styles.css';
              }
              return 'assets/[name]-[hash][extname]';
            },
          },
        },
      },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/__tests__/setup.ts'],
  },
}));
