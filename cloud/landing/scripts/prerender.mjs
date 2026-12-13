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

const routeDefinitions = [
  { slug: undefined, appId: undefined },
  { slug: 'privacy', appId: 'privacy' },
  { slug: 'dpia', appId: 'privacy' },
  { slug: 'security', appId: 'privacy' },
  { slug: 'architecture', appId: 'architecture' },
  { slug: 'plans', appId: 'plans' },
  { slug: 'features', appId: 'features' },
  { slug: 'authors', appId: 'authors' },
  { slug: 'faq', appId: 'faq' },
];

const routes = [];
for (const def of routeDefinitions) {
  const viPath = def.slug ? `/${def.slug}/` : '/';
  const enPath = def.slug ? `/en/${def.slug}/` : '/en/';
  routes.push({
    locale: 'vi',
    template: viTemplate,
    slug: def.slug,
    appId: def.appId,
    canonicalPath: viPath,
    viPath,
    enPath,
    out: def.slug ? `dist/${def.slug}/index.html` : 'dist/index.html',
  });
  routes.push({
    locale: 'en',
    template: enTemplate,
    slug: def.slug,
    appId: def.appId,
    canonicalPath: enPath,
    viPath,
    enPath,
    out: def.slug ? `dist/en/${def.slug}/index.html` : 'dist/en/index.html',
  });
}

function applyRouteSeoLinks(html, { canonicalPath, viPath, enPath }) {
  return html
    .replace(/<link rel="canonical" href="[^"]*"\s*\/?>/, `<link rel="canonical" href="${canonicalPath}" />`)
    .replace(/<link rel="alternate" hreflang="vi" href="[^"]*"\s*\/?>/, `<link rel="alternate" hreflang="vi" href="${viPath}" />`)
    .replace(/<link rel="alternate" hreflang="en" href="[^"]*"\s*\/?>/, `<link rel="alternate" hreflang="en" href="${enPath}" />`)
    .replace(/<link rel="alternate" hreflang="x-default" href="[^"]*"\s*\/?>/, `<link rel="alternate" hreflang="x-default" href="${viPath}" />`)
    .replace(/<meta property="og:url" content="[^"]*"\s*\/?>/, `<meta property="og:url" content="${canonicalPath}" />`);
}

for (const route of routes) {
  const outPath = resolve(rootDir, route.out);
  await mkdir(dirname(outPath), { recursive: true });
  const appHtml = renderPage(route.locale, route.appId, route.slug);
  const withAppHtml = route.template.replace('<!--app-html-->', appHtml);
  const rendered = applyRouteSeoLinks(withAppHtml, route);
  await writeFile(outPath, rendered, 'utf8');
}

await rm(resolve(rootDir, '.ssr-temp'), { recursive: true, force: true });
console.log(`Pre-rendered ${routes.length} bilingual static routes successfully.`);
