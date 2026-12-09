/**
 * schema.org JSON-LD built from content files only (spec P8): nothing business-specific here.
 * Rendered by Base.astro in a `<script type="application/ld+json">`.
 */
import type { CollectionEntry } from 'astro:content';
import { siteConfig } from '../../site.config';
import { bi, type Lang } from '../i18n';

type Site = CollectionEntry<'site'>['data'];
type Horaires = CollectionEntry<'horaires'>['data'];
export type JsonLd = Record<string, unknown>;

const dayNames: Record<string, string> = {
  lundi: 'Monday',
  mardi: 'Tuesday',
  mercredi: 'Wednesday',
  jeudi: 'Thursday',
  vendredi: 'Friday',
  samedi: 'Saturday',
  dimanche: 'Sunday',
};

const abs = (p: string) => new URL(p, siteConfig.url).href;

function address(site: Site) {
  return {
    '@type': 'PostalAddress',
    streetAddress: site.adresse,
    postalCode: site.code_postal,
    addressLocality: site.ville,
    addressCountry: 'FR',
  };
}

/** Business identity shared by every node: the same `@id` lets crawlers merge them. */
function business(site: Site) {
  return {
    '@id': abs('/#etablissement'),
    name: site.nom,
    address: address(site),
    telephone: site.telephone,
    email: site.email,
    url: abs('/'),
  };
}

export function restaurant(site: Site, horaires: Horaires, lang: Lang, menuUrl: string, bookUrl: string): JsonLd {
  return {
    '@context': 'https://schema.org',
    '@type': 'Restaurant',
    ...business(site),
    description: bi(lang, site.accroche_fr, site.accroche_en),
    geo: { '@type': 'GeoCoordinates', latitude: site.latitude, longitude: site.longitude },
    servesCuisine: site.cuisine,
    priceRange: site.gamme_prix,
    hasMenu: abs(menuUrl),
    acceptsReservations: abs(bookUrl),
    openingHoursSpecification: horaires.jours.flatMap((j) =>
      j.services.map((s) => ({
        '@type': 'OpeningHoursSpecification',
        dayOfWeek: `https://schema.org/${dayNames[j.jour]}`,
        opens: s.debut,
        closes: s.fin,
      })),
    ),
    sameAs: site.reseaux.map((r) => r.url),
  };
}

export function lodging(
  site: Site,
  room: CollectionEntry<'chambres'>['data'],
  times: { arrivee: string; depart: string },
  lang: Lang,
  url: string,
): JsonLd {
  return {
    '@context': 'https://schema.org',
    '@type': 'LodgingBusiness',
    ...business(site),
    checkinTime: times.arrivee,
    checkoutTime: times.depart,
    containsPlace: {
      '@type': 'HotelRoom',
      name: bi(lang, room.titre_fr, room.titre_en),
      description: bi(lang, room.description_fr, room.description_en),
      url: abs(url),
      occupancy: { '@type': 'QuantitativeValue', maxValue: room.capacite },
      bed: bi(lang, room.lit_fr, room.lit_en),
      amenityFeature: bi(lang, room.equipements_fr, room.equipements_en).map((name) => ({
        '@type': 'LocationFeatureSpecification',
        name,
        value: true,
      })),
    },
    makesOffer: {
      '@type': 'Offer',
      priceCurrency: 'EUR',
      priceSpecification: { '@type': 'UnitPriceSpecification', price: room.prix_nuit, priceCurrency: 'EUR', unitCode: 'DAY' },
    },
  };
}

/** Offset of Europe/Paris at a wall-clock date, as "+01:00" or "+02:00". */
function parisOffset(date: string, time: string): string {
  const guess = new Date(`${date}T${time}:00Z`);
  const name = new Intl.DateTimeFormat('en-GB', { timeZone: 'Europe/Paris', timeZoneName: 'longOffset' })
    .formatToParts(guess)
    .find((p) => p.type === 'timeZoneName')!.value; // "GMT+01:00"
  return name === 'GMT' ? '+00:00' : name.slice(3);
}

export function events(site: Site, list: CollectionEntry<'evenements'>[], lang: Lang, url: string): JsonLd[] {
  return list.map(({ data: e }) => ({
    '@context': 'https://schema.org',
    '@type': 'Event',
    name: bi(lang, e.titre_fr, e.titre_en),
    description: bi(lang, e.description_fr, e.description_en),
    startDate: `${e.date}T${e.heure}:00${parisOffset(e.date, e.heure)}`,
    eventAttendanceMode: 'https://schema.org/OfflineEventAttendanceMode',
    eventStatus: 'https://schema.org/EventScheduled',
    location: { '@type': 'Place', name: site.nom, address: address(site) },
    organizer: { '@type': 'Organization', name: site.nom, url: abs('/') },
    offers: {
      '@type': 'Offer',
      price: e.prix,
      priceCurrency: 'EUR',
      url: abs(url),
      availability: 'https://schema.org/InStock',
    },
  }));
}

export function products(site: Site, list: CollectionEntry<'paniers'>[], lang: Lang, url: string): JsonLd[] {
  return list.map(({ data: p }) => ({
    '@context': 'https://schema.org',
    '@type': 'Product',
    name: bi(lang, p.titre_fr, p.titre_en),
    description: bi(lang, p.description_fr, p.description_en),
    brand: { '@type': 'Brand', name: site.nom },
    offers: {
      '@type': 'Offer',
      price: p.prix,
      priceCurrency: 'EUR',
      url: abs(url),
      availability: 'https://schema.org/InStock',
      seller: { '@type': 'Organization', name: site.nom },
    },
  }));
}
