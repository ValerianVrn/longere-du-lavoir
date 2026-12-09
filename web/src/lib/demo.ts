import { z } from 'astro/zod';
import type { CollectionEntry } from 'astro:content';
import { carteSchema, equipeSchema, maisonSchema, paniersSchema } from './schemas';
import { siteConfig, themes, type ThemeKey } from '../../site.config';
import { getMaison, getOrdered, getSite } from './content';

/**
 * Content per demo theme (D1, ADR 0006). The default theme's content is the Pages CMS content;
 * the other themes' content lives in src/demo/<theme>.json and is only read when siteConfig.demo is true.
 * Pages render one block per variant with `data-variant`; CSS keyed on <html data-theme> shows one.
 */

const variantSchema = z.strictObject({
  site: z.strictObject({
    activite_fr: z.string().min(1),
    activite_en: z.string().min(1),
    accroche_fr: z.string().min(1),
    accroche_en: z.string().min(1),
  }),
  maison: maisonSchema.omit({ photo_accueil: true, photos: true }),
  equipe: z.array(equipeSchema),
  carte: z.record(z.string(), carteSchema),
  paniers: z.record(z.string(), paniersSchema),
});

type Entry<C extends 'carte' | 'paniers' | 'equipe'> = { id: string; data: CollectionEntry<C>['data'] };

export interface Variant {
  theme: ThemeKey;
  site: z.infer<typeof variantSchema>['site'];
  maison: z.infer<typeof variantSchema>['maison'];
  equipe: Entry<'equipe'>[];
  carte: Entry<'carte'>[];
  paniers: Entry<'paniers'>[];
}

const files = import.meta.glob<{ default: unknown }>('../demo/*.json', { eager: true });

const byOrder = <T extends { data: { ordre: number } }>(list: T[]) => list.sort((a, b) => a.data.ordre - b.data.ordre);

/** The default theme first, then (demo only) one variant per other theme that has a src/demo file. */
export async function getVariants(): Promise<Variant[]> {
  const site = await getSite();
  const maison = await getMaison();
  const base: Variant = {
    theme: siteConfig.theme,
    site: { activite_fr: site.activite_fr, activite_en: site.activite_en, accroche_fr: site.accroche_fr, accroche_en: site.accroche_en },
    maison,
    equipe: await getOrdered('equipe'),
    carte: await getOrdered('carte'),
    paniers: await getOrdered('paniers'),
  };
  if (!siteConfig.demo) return [base];
  const others = (Object.keys(themes) as ThemeKey[]).filter((k) => k !== siteConfig.theme);
  const variants = others.flatMap((theme) => {
    const file = files[`../demo/${theme}.json`];
    if (!file) return [];
    const v = variantSchema.parse(file.default);
    return [
      {
        theme,
        site: v.site,
        maison: v.maison,
        equipe: byOrder(v.equipe.map((data, i) => ({ id: `${theme}-${i}`, data }))),
        carte: byOrder(Object.entries(v.carte).map(([id, data]) => ({ id, data }))),
        paniers: byOrder(Object.entries(v.paniers).map(([id, data]) => ({ id, data }))),
      },
    ];
  });
  return [base, ...variants];
}

/** `data-variant` on a variant's block, only when there are several variants. */
export function variantAttr(variants: Variant[], v: Variant): Record<string, string> {
  return variants.length > 1 ? { 'data-variant': v.theme } : {};
}

/** Hides every variant but the current theme's. The theme is on <html> before first paint (Base.astro). */
export function variantCss(defaultTheme: ThemeKey): string {
  const hide = (k: string) => `[data-variant]:not([data-variant="${k}"])`;
  const rules = [`:root:not([data-theme]) ${hide(defaultTheme)}`];
  for (const key of Object.keys(themes)) rules.push(`:root[data-theme="${key}"] ${hide(key)}`);
  return `${rules.join(',')}{display:none}`;
}
