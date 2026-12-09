import { getCollection, getEntry, type CollectionEntry } from 'astro:content';

async function single<C extends 'site' | 'horaires' | 'maison' | 'avis'>(name: C) {
  const entry = await getEntry(name, name);
  if (!entry) throw new Error(`Missing content file src/content/${name}.json`);
  return entry.data as CollectionEntry<C>['data'];
}

export const getSite = () => single('site');
export const getHoraires = () => single('horaires');
export const getMaison = () => single('maison');
export const getAvis = async () => (await single('avis')).avis;

type Ordered = 'carte' | 'equipe' | 'chambres' | 'paniers' | 'evenements';

/** Collection entries sorted by their `ordre` field. */
export async function getOrdered<C extends Ordered>(name: C): Promise<CollectionEntry<C>[]> {
  const entries = await getCollection(name);
  return entries.sort((a, b) => a.data.ordre - b.data.ordre);
}
