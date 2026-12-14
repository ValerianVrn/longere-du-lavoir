import { defineConfig } from 'astro/config';
import tailwindcss from '@tailwindcss/vite';
import preact from '@astrojs/preact';
import sitemap from '@astrojs/sitemap';
import { siteConfig } from './site.config';

/** Pages marked noindex in Base.astro, kept out of the sitemap. */
export const noindexPaths = ['/admin', '/connexion', '/merci', '/en/thank-you', '/404'];

export default defineConfig({
  // Read it with `import.meta.env.SITE`, not siteConfig.url: each environment has its own address.
  site: process.env.SITE_URL || siteConfig.url,
  output: 'static',
  // URLs never end in "/" (canonical form); staticwebapp.config.json has trailingSlash "never"
  // so SWA serves /carte from carte/index.html and redirects /carte/ → /carte.
  trailingSlash: 'never',
  devToolbar: { enabled: false },
  // Hashes every inline script and style into a <meta> CSP (script-src/style-src) on each page;
  // the other directives are HTTP headers in staticwebapp.config.json.
  security: { csp: true },
  integrations: [
    preact(),
    // No `i18n` option: English pages use English slugs, so pairing by path would be wrong.
    // hreflang alternates are in each page's <head> (Base.astro).
    sitemap({
      filter: (page) => !noindexPaths.some((p) => new URL(page).pathname.startsWith(p)),
    }),
  ],
  i18n: {
    defaultLocale: 'fr',
    locales: ['fr', 'en'],
    routing: { prefixDefaultLocale: false },
  },
  vite: {
    plugins: [tailwindcss()],
  },
});
