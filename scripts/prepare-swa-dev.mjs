// Prepares web/dist for a dev deployment to Azure Static Web Apps:
// - takes web/dist/staticwebapp.config.json, written by `npm run build` (repo-root config + CSP hashes),
//   where SWA reads it;
// - adds an X-Robots-Tag header that keeps the dev copy out of search engines. robots.txt stays the site's own:
//   "Disallow: /" would stop search engines from seeing the header, and LinkedIn from showing a link preview.
// Usage: node scripts/prepare-swa-dev.mjs   (after `npm run build` in web/)
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';

const root = new URL('..', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
const dist = join(root, 'web', 'dist');
if (!existsSync(join(dist, 'index.html')) || !existsSync(join(dist, 'staticwebapp.config.json'))) {
  console.error('web/dist/index.html or web/dist/staticwebapp.config.json is missing: run `npm run build` in web/ first.');
  process.exit(1);
}

const config = JSON.parse(readFileSync(join(dist, 'staticwebapp.config.json'), 'utf8'));
config.globalHeaders = { ...config.globalHeaders, 'X-Robots-Tag': 'noindex, nofollow' };
writeFileSync(join(dist, 'staticwebapp.config.json'), JSON.stringify(config, null, 2) + '\n');

console.log('web/dist ready for dev: noindex header added.');
