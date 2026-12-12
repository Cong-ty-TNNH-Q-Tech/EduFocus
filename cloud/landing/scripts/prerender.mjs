import { mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const rootDir = process.cwd();
const ssrModulePath = pathToFileURL(resolve(rootDir, '.ssr-temp/entry-server.js')).href;
const { renderPage } = await import(ssrModulePath);

const viTemplate = await readFile(resolve(rootDir, 'dist/index.html'), 'utf8');
const enTemplate = await readFile(resolve(rootDir, 'dist/en/index.html'), 'utf8');

if (!viTemplate.includes('<!--app-html-->') || !enTemplate.includes('<!--app-html-->')) {
  throw new Error('Missing <!--app-html--> placeholder in built HTML templates.');
}

const routes = [
  { locale: 'vi', template: viTemplate, appId: undefined, out: 'dist/index.html' },
  { locale: 'vi', template: viTemplate, appId: 'privacy', out: 'dist/privacy/index.html' },
  { locale: 'vi', template: viTemplate, appId: 'privacy', out: 'dist/dpia/index.html' },
  { locale: 'vi', template: viTemplate, appId: 'privacy', out: 'dist/security/index.html' },
  { locale: 'vi', template: viTemplate, appId: 'architecture', out: 'dist/architecture/index.html' },
  { locale: 'en', template: enTemplate, appId: undefined, out: 'dist/en/index.html' },
  { locale: 'en', template: enTemplate, appId: 'privacy', out: 'dist/en/privacy/index.html' },
  { locale: 'en', template: enTemplate, appId: 'privacy', out: 'dist/en/dpia/index.html' },
  { locale: 'en', template: enTemplate, appId: 'privacy', out: 'dist/en/security/index.html' },
  { locale: 'en', template: enTemplate, appId: 'architecture', out: 'dist/en/architecture/index.html' },
];

for (const route of routes) {
  const outPath = resolve(rootDir, route.out);
  await mkdir(dirname(outPath), { recursive: true });
  const appHtml = renderPage(route.locale, route.appId);
  const rendered = route.template.replace('<!--app-html-->', appHtml);
  await writeFile(outPath, rendered, 'utf8');
}

await rm(resolve(rootDir, '.ssr-temp'), { recursive: true, force: true });
console.log('Pre-rendered /, /en/, and internal compliance/architecture static routes successfully.');
