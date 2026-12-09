import type { Lang } from '../i18n';

/** 9,50 € / 16 € in French; €9.50 / €16 in English. */
export function euros(amount: number, lang: Lang): string {
  const whole = Number.isInteger(amount);
  return new Intl.NumberFormat(lang === 'fr' ? 'fr-FR' : 'en-GB', {
    style: 'currency',
    currency: 'EUR',
    minimumFractionDigits: whole ? 0 : 2,
    maximumFractionDigits: 2,
  }).format(amount);
}

/** "19:30" → "19 h 30" (fr) or "19:30" (en); "12:00" → "12 h". */
export function hour(hhmm: string, lang: Lang): string {
  if (lang === 'en') return hhmm;
  const [h, m] = hhmm.split(':');
  return m === '00' ? `${Number(h)} h` : `${Number(h)} h ${m}`;
}

export function hourRange(from: string, to: string, lang: Lang): string {
  return `${hour(from, lang)} – ${hour(to, lang)}`;
}

/** "+33 2 00 00 00 00" → "tel:+33200000000". */
export function telHref(phone: string): string {
  return `tel:${phone.replace(/[^\d+]/g, '')}`;
}

/** French national format for display: "+33 2 00 00 00 00" → "02 00 00 00 00". */
export function phoneDisplay(phone: string, lang: Lang): string {
  if (lang === 'fr' && phone.startsWith('+33')) return `0${phone.slice(3).trim()}`;
  return phone;
}

export function directionsUrl(lat: number, lng: number): string {
  return `https://www.google.com/maps/dir/?api=1&destination=${lat},${lng}`;
}

export function osmUrl(lat: number, lng: number): string {
  return `https://www.openstreetmap.org/?mlat=${lat}&mlon=${lng}#map=16/${lat}/${lng}`;
}

/** "2027-01-15" → "vendredi 15 janvier 2027" / "Friday 15 January 2027". Dates are calendar dates (no time zone). */
export function longDate(isoDate: string, lang: Lang): string {
  const [y, m, d] = isoDate.split('-').map(Number) as [number, number, number];
  return new Intl.DateTimeFormat(lang === 'fr' ? 'fr-FR' : 'en-GB', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  }).format(new Date(Date.UTC(y, m - 1, d)));
}
