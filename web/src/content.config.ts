import { defineCollection } from 'astro:content';
import { glob } from 'astro/loaders';
import { allergenes, categories, contentCollections, jours } from './lib/schemas';

export { allergenes, categories, jours };

/**
 * Content edited by the merchant in /admin (ADR 0007). The schemas, labels and paths live in src/lib/schemas.ts
 * (`contentCollections`), the only description of the content; this file only turns them into Astro collections.
 * Files are JSON so the API (C#) reads the same source without a YAML parser (ADR 0001).
 */

const base = './src/content';

const file = (c: { chemin: string }) => glob({ pattern: c.chemin, base });
const folder = (c: { chemin: string }) => glob({ pattern: '*.json', base: `${base}/${c.chemin}` });
const { site, horaires, carte, menus_fetes, maison, equipe, chambres, paniers, evenements, annonces, avis, credits, legal } = contentCollections;

export const collections = {
  site: defineCollection({ loader: file(site), schema: site.schema }),
  horaires: defineCollection({ loader: file(horaires), schema: horaires.schema }),
  carte: defineCollection({ loader: folder(carte), schema: carte.schema }),
  menus_fetes: defineCollection({ loader: folder(menus_fetes), schema: menus_fetes.schema }),
  maison: defineCollection({ loader: file(maison), schema: maison.schema }),
  equipe: defineCollection({ loader: folder(equipe), schema: equipe.schema }),
  chambres: defineCollection({ loader: folder(chambres), schema: chambres.schema }),
  paniers: defineCollection({ loader: folder(paniers), schema: paniers.schema }),
  evenements: defineCollection({ loader: folder(evenements), schema: evenements.schema }),
  annonces: defineCollection({ loader: folder(annonces), schema: annonces.schema }),
  avis: defineCollection({ loader: file(avis), schema: avis.schema }),
  credits: defineCollection({ loader: file(credits), schema: credits.schema }),
  legal: defineCollection({ loader: folder(legal), schema: legal.schema }),
};
