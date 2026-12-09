// Writes web/dist/staticwebapp.config.json: the repo-root config with a strict Content-Security-Policy header (D9).
// It hashes every inline <script> and <style> of every built page and adds the hashes to the header's
// script-src and style-src, so the header needs no 'unsafe-inline'. One header serves every page, so it
// holds the union. Astro's per-page <meta> CSP (`security.csp`) is not enough: it skips `is:inline`
// elements, and a <meta> policy only covers what comes after it in the page.
// Run by `npm run build` after `astro build`; deployments upload web/dist with this copy of the config.
import { readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { join } from 'node:path';

const web = new URL('..', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
const dist = join(web, 'dist');
const config = JSON.parse(readFileSync(join(web, '..', 'staticwebapp.config.json'), 'utf8'));

const pages = [];
(function walk(dir) {
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    if (statSync(p).isDirectory()) walk(p);
    else if (name.endsWith('.html')) pages.push(p);
  }
})(dist);

const hashes = { 'script-src': new Set(), 'style-src': new Set() };
const hash = (body) => `'sha256-${createHash('sha256').update(body, 'utf8').digest('base64')}'`;
const errors = [];
for (const page of pages) {
  const html = readFileSync(page, 'utf8');
  const meta = html.match(/<meta http-equiv="content-security-policy" content="([^"]*)"/i);
  if (!meta) {
    errors.push(`${page}: no CSP <meta> (is security.csp on in astro.config.ts?)`);
    continue;
  }
  // A style="…" attribute can't be allowed by a hash without 'unsafe-hashes': use classes instead.
  if (/<[^>]+\sstyle="/i.test(html)) errors.push(`${page}: inline style="…" attribute`);
  for (const [, attrs, body] of html.matchAll(/<script\b([^>]*)>([\s\S]*?)<\/script>/gi)) {
    if (/\ssrc=/i.test(attrs)) continue;
    // Data blocks (JSON-LD) aren't executed: CSP doesn't apply to them.
    const type = attrs.match(/\stype="([^"]*)"/i)?.[1];
    if (type && !/^(module|text\/javascript)$/i.test(type)) continue;
    hashes['script-src'].add(hash(body));
  }
  for (const [, body] of html.matchAll(/<style\b[^>]*>([\s\S]*?)<\/style>/gi)) hashes['style-src'].add(hash(body));
  // Plus what Astro hashed for the page (it also lists runtime scripts it may add).
  for (const directive of meta[1].split(';')) {
    const [name, ...values] = directive.trim().split(/\s+/);
    if (name in hashes) values.filter((v) => /^'sha(256|384|512)-/.test(v)).forEach((v) => hashes[name].add(v));
  }
}
if (pages.length === 0) errors.push('web/dist has no page: run `astro build` first.');
if (errors.length) {
  console.error('CSP header not written:\n' + errors.join('\n'));
  process.exit(1);
}

const csp = config.globalHeaders?.['Content-Security-Policy'];
if (!csp) {
  console.error('staticwebapp.config.json has no Content-Security-Policy in globalHeaders.');
  process.exit(1);
}
const strict = csp
  .split(';')
  .map((d) => d.trim())
  .filter(Boolean)
  .map((d) => {
    const [name, ...values] = d.split(/\s+/);
    const kept = values.filter((v) => v !== "'unsafe-inline'");
    return [name, ...kept, ...(name in hashes ? [...hashes[name]].sort() : [])].join(' ');
  })
  .join('; ');
if (strict.includes("'unsafe-inline'")) {
  console.error("The CSP header still contains 'unsafe-inline'.");
  process.exit(1);
}

config.globalHeaders['Content-Security-Policy'] = strict;
writeFileSync(join(dist, 'staticwebapp.config.json'), JSON.stringify(config, null, 2) + '\n');
console.log(
  `CSP header: ${hashes['script-src'].size} script and ${hashes['style-src'].size} style hashes from ${pages.length} pages, ${strict.length} characters.`,
);
