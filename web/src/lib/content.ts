import { getCollection, getEntry, type CollectionEntry } from 'astro:content';

async function single<C extends 'site' | 'horaires' | 'maison' | 'avis' | 'credits'>(name: C) {
  const entry = await getEntry(name, name);
  if (!entry) throw new Error(`Missing content file src/content/${name}.json`);
  return entry.data as CollectionEntry<C>['data'];
}

export const getSite = () => single('site');
export const getHoraires = () => single('horaires');
export const getMaison = () => single('maison');
export const getAvis = async () => (await single('avis')).avis;
export const getCredits = async () => (await single('credits')).photos;

type Ordered = 'carte' | 'equipe' | 'chambres' | 'paniers' | 'evenements';

/** Collection entries sorted by their `ordre` field. */
export async function getOrdered<C extends Ordered>(name: C): Promise<CollectionEntry<C>[]> {
  const entries = await getCollection(name);
  return entries.sort((a, b) => a.data.ordre - b.data.ordre);
}

/** Announcements not yet over at build time, by start date. The page filters them again in the browser. */
export async function getAnnonces(today: string) {
  const entries = await getCollection('annonces');
  return entries.filter((a) => a.data.fin >= today).sort((a, b) => a.data.debut.localeCompare(b.data.debut));
}

/** Events from `today` on, by date and time. */
export async function getUpcomingEvents(today: string) {
  const entries = await getCollection('evenements');
  return entries
    .filter((e) => e.data.date >= today)
    .sort((a, b) => (a.data.date + a.data.heure).localeCompare(b.data.date + b.data.heure));
}
