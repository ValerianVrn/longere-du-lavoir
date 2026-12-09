import type { Lang } from './index';

/** Public pages, with their French and English paths. */
export const routes = {
  home: { fr: '/', en: '/en' },
  carte: { fr: '/carte', en: '/en/menu' },
  reserver: { fr: '/reserver', en: '/en/book' },
  chambres: { fr: '/chambres', en: '/en/rooms' },
  paniers: { fr: '/paniers', en: '/en/baskets' },
  panier: { fr: '/paniers/panier', en: '/en/baskets/basket' },
  agenda: { fr: '/agenda', en: '/en/events' },
  contact: { fr: '/contact', en: '/en/contact' },
  merci: { fr: '/merci', en: '/en/thank-you' },
  mentions: { fr: '/mentions-legales', en: '/en/legal-notice' },
  confidentialite: { fr: '/confidentialite', en: '/en/privacy' },
  cgv: { fr: '/cgv', en: '/en/terms' },
} as const satisfies Record<string, Record<Lang, string>>;

export type RouteKey = keyof typeof routes;
export type Alternates = Record<Lang, string>;

export function path(key: RouteKey, lang: Lang): string {
  return routes[key][lang];
}

export function chambrePaths(slug: string): Alternates {
  return { fr: `${routes.chambres.fr}/${slug}`, en: `${routes.chambres.en}/${slug}` };
}
