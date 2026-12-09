import type { CollectionEntry } from 'astro:content';
import { useTranslations, type Lang } from '../i18n';
import { hourRange } from './format';

type Horaires = CollectionEntry<'horaires'>['data'];
type Day = Horaires['jours'][number];

function servicesText(day: Day, lang: Lang): string {
  const t = useTranslations(lang);
  return day.services.map((s) => hourRange(s.debut, s.fin, lang)).join(` ${t('hours.and')} `);
}

function capitalize(s: string): string {
  return s.charAt(0).toUpperCase() + s.slice(1);
}

/** "Mardi au samedi · 12:00 – 14:00 et 19:00 – 21:30 ; dimanche · 12:00 – 14:00": consecutive days with the same hours are grouped. */
export function weekSummary(horaires: Horaires, lang: Lang): string {
  const t = useTranslations(lang);
  const groups: { from: Day; to: Day; text: string }[] = [];
  for (const day of horaires.jours) {
    if (day.services.length === 0) continue;
    const text = servicesText(day, lang);
    const last = groups.at(-1);
    const prevIndex = last ? horaires.jours.indexOf(last.to) : -2;
    if (last && last.text === text && prevIndex === horaires.jours.indexOf(day) - 1) last.to = day;
    else groups.push({ from: day, to: day, text });
  }
  const parts = groups.map((g) => {
    const from = t(`day.${g.from.jour}`);
    const days = g.from === g.to ? from : `${from} ${t('hours.to')} ${t(`day.${g.to.jour}`)}`;
    return `${days} · ${g.text}`;
  });
  return capitalize(parts.join(' ; '));
}

/** One line per weekday, for the contact page. */
export function weekLines(horaires: Horaires, lang: Lang): { day: string; text: string }[] {
  const t = useTranslations(lang);
  return horaires.jours.map((d) => ({
    day: capitalize(t(`day.${d.jour}`)),
    text: d.services.length ? servicesText(d, lang) : t('hours.closed'),
  }));
}
