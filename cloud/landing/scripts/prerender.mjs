import { readFile, rm, writeFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const rootDir = process.cwd();
const ssrModulePath = pathToFileURL(resolve(rootDir, '.ssr-temp/entry-server.js')).href;
const { renderPage } = await import(ssrModulePath);

const pages = [
  { locale: 'vi', htmlPath: resolve(rootDir, 'dist/index.html') },
  { locale: 'en', htmlPath: resolve(rootDir, 'dist/en/index.html') },
];

for (const page of pages) {
  const template = await readFile(page.htmlPath, 'utf8');
  const appHtml = renderPage(page.locale);
  if (!template.includes('<!--app-html-->')) {
    throw new Error(`Missing <!--app-html--> placeholder in ${page.htmlPath}`);
  }
  const rendered = template.replace('<!--app-html-->', appHtml);
  await writeFile(page.htmlPath, rendered, 'utf8');
}

await rm(resolve(rootDir, '.ssr-temp'), { recursive: true, force: true });
console.log('Pre-rendered / and /en/ static HTML successfully.');
