import { z } from 'astro/zod';

/**
 * Content schemas shared by src/content.config.ts (Pages CMS collections) and src/lib/demo.ts (demo
 * content per theme, D1). Kept out of content.config.ts so pages can import them without the loaders.
 */

export const allergenes = [
  'gluten', 'crustaces', 'oeufs', 'poissons', 'arachides', 'soja', 'lait',
  'fruits-a-coque', 'celeri', 'moutarde', 'sesame', 'sulfites', 'lupin', 'mollusques',
] as const;

export const categories = ['menus', 'entrees', 'galettes', 'plats', 'crepes', 'desserts', 'fromages', 'boissons'] as const;

export const price = z.number().nonnegative().multipleOf(0.01);

export const photo = z.strictObject({
  image: z.string(),
  alt_fr: z.string().min(1),
  alt_en: z.string().min(1),
});

/** Image that may be left empty; its descriptions are required once an image is set. */
export const optionalImage = z
  .strictObject({ image: z.string(), alt_fr: z.string(), alt_en: z.string() })
  .refine((p) => !p.image || (p.alt_fr.trim() !== '' && p.alt_en.trim() !== ''), {
    message: "Décrivez l'image en français et en anglais",
    path: ['alt_fr'],
  });

export const carteSchema = z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    description_fr: z.string(),
    description_en: z.string(),
    prix: price,
    categorie: z.enum(categories),
    allergenes: z.array(z.enum(allergenes)),
    menu_du_jour: z.boolean(),
    /** Optional photo, shown in the home page's cuisine section (F2). */
    photo: optionalImage,
    ordre: z.number().int(),
  });

export const maisonSchema = z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    paragraphes_fr: z.array(z.string().min(1)).min(1),
    paragraphes_en: z.array(z.string().min(1)).min(1),
    /** Large photo at the top of the home page. */
    photo_accueil: photo,
    photos: z.array(photo),
    cuisine_titre_fr: z.string().min(1),
    cuisine_titre_en: z.string().min(1),
    cuisine_texte_fr: z.string().min(1),
    cuisine_texte_en: z.string().min(1),
  });

export const equipeSchema = z.strictObject({
    nom: z.string().min(1),
    role_fr: z.string().min(1),
    role_en: z.string().min(1),
    texte_fr: z.string().min(1),
    texte_en: z.string().min(1),
    photo,
    ordre: z.number().int(),
  });

export const paniersSchema = z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    description_fr: z.string(),
    description_en: z.string(),
    prix: price.positive(),
    /** Name of the choice shown above the option chips (e.g. "Garniture"); empty when there is no option. */
    options_titre_fr: z.string(),
    options_titre_en: z.string(),
    options: z.array(
      z.strictObject({ nom_fr: z.string().min(1), nom_en: z.string().min(1), supplement: price, epuise: z.boolean().default(false) }),
    ),
    delai_commande_h: z.number().int().nonnegative(),
    photo,
    ordre: z.number().int(),
  }).refine((p) => p.options.length === 0 || (p.options_titre_fr.trim() !== '' && p.options_titre_en.trim() !== ''), {
    message: 'options_titre_fr and options_titre_en are required when the product has options',
    path: ['options_titre_fr'],
  });

const isoDate = z.string().regex(/^\d{4}-\d{2}-\d{2}$/, 'Date au format AAAA-MM-JJ');

/**
 * Festive menu (I7: Christmas, Valentine's Day…), shown as a section of the menu page from `debut` to `fin` included,
 * filtered in the browser too. Its anchor on the menu page is the file name (`/carte#menu-de-noel`).
 */
export const menuFeteSchema = z
  .strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    /** Short text, e.g. the days it is served. */
    description_fr: z.string(),
    description_en: z.string(),
    prix: price.positive(),
    plats: z
      .array(
        z.strictObject({
          nom_fr: z.string().min(1),
          nom_en: z.string().min(1),
          allergenes: z.array(z.enum(allergenes)),
        }),
      )
      .min(1),
    debut: isoDate,
    fin: isoDate,
  })
  .refine((m) => m.fin >= m.debut, { message: 'La date de fin doit suivre la date de début', path: ['fin'] });
