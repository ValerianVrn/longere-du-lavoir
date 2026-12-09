// Prepares web/dist for a dev deployment to Azure Static Web Apps:
// - copies staticwebapp.config.json (kept at the repo root) next to the built site, where SWA reads it;
// - adds an X-Robots-Tag header and a robots.txt that keep the dev copy out of search engines.
// Usage: node scripts/prepare-swa-dev.mjs   (after `npm run build` in web/)
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';

const root = new URL('..', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
const dist = join(root, 'web', 'dist');
if (!existsSync(join(dist, 'index.html'))) {
  console.error('web/dist/index.html is missing: run `npm run build` in web/ first.');
  process.exit(1);
}

const config = JSON.parse(readFileSync(join(root, 'staticwebapp.config.json'), 'utf8'));
config.globalHeaders = { ...config.globalHeaders, 'X-Robots-Tag': 'noindex, nofollow' };
writeFileSync(join(dist, 'staticwebapp.config.json'), JSON.stringify(config, null, 2) + '\n');
writeFileSync(join(dist, 'robots.txt'), 'User-agent: *\nDisallow: /\n');

console.log('web/dist ready for dev: staticwebapp.config.json copied, noindex header and robots.txt added.');
