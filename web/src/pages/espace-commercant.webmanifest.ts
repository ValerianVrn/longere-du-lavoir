import type { APIRoute } from 'astro';
import { siteConfig, themes } from '../../site.config';

/**
 * Web app manifest of the merchant page (F17), linked from /admin only, so the merchant can add it to the home screen.
 * It sits outside /admin: the browser fetches manifests without the login cookie, and /admin* needs the admin role.
 */
export const GET: APIRoute = () => {
  const theme = themes[siteConfig.theme];
  return new Response(
    JSON.stringify({
      name: 'Espace commerçant',
      short_name: 'Commerçant',
      lang: 'fr',
      start_url: '/admin',
      scope: '/admin',
      display: 'standalone',
      background_color: theme.bg,
      theme_color: theme.bg,
      icons: [
        { src: '/icons/espace-commercant-192.png', sizes: '192x192', type: 'image/png' },
        { src: '/icons/espace-commercant-512.png', sizes: '512x512', type: 'image/png' },
      ],
    }),
    { headers: { 'Content-Type': 'application/manifest+json; charset=utf-8' } },
  );
};
