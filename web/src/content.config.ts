import { defineCollection } from 'astro:content';
import { glob } from 'astro/loaders';
import { z } from 'astro/zod';

/**
 * Content edited by the merchant in Pages CMS. Keep aligned with .pages.yml and the i18n files
 * (skill adding-content-collection). Files are JSON so the API (C#) reads the same source
 * without a YAML parser: the server is the authority for prices and capacities.
 * Objects are strict: a field present in a file but missing from the schema fails the build.
 */

const base = './src/content';

export const allergenes = [
  'gluten', 'crustaces', 'oeufs', 'poissons', 'arachides', 'soja', 'lait',
  'fruits-a-coque', 'celeri', 'moutarde', 'sesame', 'sulfites', 'lupin', 'mollusques',
] as const;

export const categories = ['menus', 'entrees', 'galettes', 'plats', 'crepes', 'desserts', 'fromages', 'boissons'] as const;

export const jours = ['lundi', 'mardi', 'mercredi', 'jeudi', 'vendredi', 'samedi', 'dimanche'] as const;

const time = z.string().regex(/^([01]\d|2[0-3]):[0-5]\d$/, 'Heure au format HH:MM');
const isoDate = z.string().regex(/^\d{4}-\d{2}-\d{2}$/, 'Date au format AAAA-MM-JJ');
const price = z.number().nonnegative().multipleOf(0.01);

const photo = z.strictObject({
  image: z.string(),
  alt_fr: z.string().min(1),
  alt_en: z.string().min(1),
});

const optionalImage = z
  .strictObject({ image: z.string(), alt_fr: z.string(), alt_en: z.string() })
  .refine((p) => !p.image || (p.alt_fr.trim() !== '' && p.alt_en.trim() !== ''), {
    message: "Décrivez l'image en français et en anglais",
    path: ['alt_fr'],
  });

const link = z.union([z.literal(''), z.string().regex(/^(\/|https:\/\/)\S*$/, 'Lien commençant par / ou https://')]);

const site = defineCollection({
  loader: glob({ pattern: 'site.json', base }),
  schema: z.strictObject({
    nom: z.string().min(1),
    accroche_fr: z.string().min(1),
    accroche_en: z.string().min(1),
    activite_fr: z.string().min(1),
    activite_en: z.string().min(1),
    adresse: z.string().min(1),
    code_postal: z.string().min(1),
    ville: z.string().min(1),
    telephone: z.string().regex(/^\+?[\d ]+$/),
    email: z.email(),
    latitude: z.number().min(-90).max(90),
    longitude: z.number().min(-180).max(180),
    cuisine: z.string().min(1),
    gamme_prix: z.string().min(1),
    reseaux: z.array(z.strictObject({ nom: z.string().min(1), url: z.url() })),
    /** Optional link to the Google page with all reviews (F4), shown under the reviews. */
    avis_google_url: z.union([z.literal(''), z.url({ protocol: /^https$/ })]),
  }),
});

const service = z
  .object({
    service: z.enum(['midi', 'soir']),
    debut: time,
    fin: time,
    derniere_arrivee: time,
    pas_minutes: z.number().int().refine((n) => n === 15 || n === 30, 'Pas de 15 ou 30 minutes'),
    capacite: z.number().int().positive(),
  })
  .refine((s) => s.debut <= s.derniere_arrivee && s.derniere_arrivee < s.fin, {
    message: 'Début ≤ dernière arrivée < fin',
  });

const horaires = defineCollection({
  loader: glob({ pattern: 'horaires.json', base }),
  schema: z.strictObject({
    jours: z
      .array(z.strictObject({ jour: z.enum(jours), services: z.array(service) }))
      .length(7)
      .refine((j) => j.every((d, i) => d.jour === jours[i]), 'Les sept jours, du lundi au dimanche'),
    fermetures: z.array(z.strictObject({ date: isoDate, motif_fr: z.string().min(1), motif_en: z.string().min(1) })),
    /** Takeaway pickup slots (P5), shared by every basket. Closures apply too. */
    retrait: z
      .strictObject({
        jours: z.array(z.enum(jours)),
        debut: time,
        fin: time,
        pas_minutes: z.number().int().refine((n) => n === 15 || n === 30 || n === 60, 'Pas de 15, 30 ou 60 minutes'),
        commandes_par_creneau: z.number().int().positive(),
      })
      .refine((r) => r.debut < r.fin, { message: 'Début avant fin' }),
  }),
});

const carte = defineCollection({
  loader: glob({ pattern: '*.json', base: `${base}/carte` }),
  schema: z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    description_fr: z.string(),
    description_en: z.string(),
    prix: price,
    categorie: z.enum(categories),
    allergenes: z.array(z.enum(allergenes)),
    menu_du_jour: z.boolean(),
    ordre: z.number().int(),
  }),
});

const maison = defineCollection({
  loader: glob({ pattern: 'maison.json', base }),
  schema: z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    paragraphes_fr: z.array(z.string().min(1)).min(1),
    paragraphes_en: z.array(z.string().min(1)).min(1),
    photos: z.array(photo),
    cuisine_titre_fr: z.string().min(1),
    cuisine_titre_en: z.string().min(1),
    cuisine_texte_fr: z.string().min(1),
    cuisine_texte_en: z.string().min(1),
  }),
});

const equipe = defineCollection({
  loader: glob({ pattern: '*.json', base: `${base}/equipe` }),
  schema: z.strictObject({
    nom: z.string().min(1),
    role_fr: z.string().min(1),
    role_en: z.string().min(1),
    texte_fr: z.string().min(1),
    texte_en: z.string().min(1),
    photo,
    ordre: z.number().int(),
  }),
});

const chambres = defineCollection({
  loader: glob({ pattern: '*.json', base: `${base}/chambres` }),
  schema: z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    description_fr: z.string().min(1),
    description_en: z.string().min(1),
    capacite: z.number().int().positive(),
    prix_nuit: price.positive(),
    acompte_pct: z.number().int().min(0).max(100),
    lit_fr: z.string().min(1),
    lit_en: z.string().min(1),
    equipements_fr: z.array(z.string().min(1)),
    equipements_en: z.array(z.string().min(1)),
    photos: z.array(photo).min(1),
    ordre: z.number().int(),
  }),
});

const paniers = defineCollection({
  loader: glob({ pattern: '*.json', base: `${base}/paniers` }),
  schema: z.strictObject({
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
  }),
});

const evenements = defineCollection({
  loader: glob({ pattern: '*.json', base: `${base}/evenements` }),
  schema: z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    description_fr: z.string(),
    description_en: z.string(),
    date: isoDate,
    heure: time,
    places: z.number().int().positive(),
    prix: price,
    /** Optional photo or flyer (F13); the descriptions are required once there is an image. */
    image: optionalImage,
    ordre: z.number().int(),
  }),
});

/** Home page banner (F3), shown from `debut` to `fin` included, filtered in the browser too. */
const annonces = defineCollection({
  loader: glob({ pattern: '*.json', base: `${base}/annonces` }),
  schema: z
    .strictObject({
      titre_fr: z.string().min(1),
      titre_en: z.string().min(1),
      texte_fr: z.string(),
      texte_en: z.string(),
      /** Optional link, a page of the site ("/carte") or a full address ("https://…"). */
      lien_fr: link,
      lien_en: link,
      debut: isoDate,
      fin: isoDate,
    })
    .refine((a) => a.fin >= a.debut, { message: 'La date de fin doit suivre la date de début', path: ['fin'] }),
});

const avis = defineCollection({
  loader: glob({ pattern: 'avis.json', base }),
  schema: z.strictObject({
    avis: z.array(
      z.strictObject({
        auteur: z.string().min(1),
        note: z.number().int().min(1).max(5),
        texte_fr: z.string().min(1),
        texte_en: z.string().min(1),
        /** Where the review comes from (F4): "google" for a review copied by hand from the Google page, "fictif" for the demo. */
        source: z.enum(['google', 'fictif']),
      }),
    ),
  }),
});

/** Legal pages (P8): one file per page, ids fixed (mentions, confidentialite, cgv). Paragraphs separated by line breaks. */
const legal = defineCollection({
  loader: glob({ pattern: '*.json', base: `${base}/legal` }),
  schema: z.strictObject({
    titre_fr: z.string().min(1),
    titre_en: z.string().min(1),
    intro_fr: z.string(),
    intro_en: z.string(),
    sections: z.array(
      z.strictObject({
        titre_fr: z.string().min(1),
        titre_en: z.string().min(1),
        texte_fr: z.string().min(1),
        texte_en: z.string().min(1),
      }),
    ),
    mis_a_jour: isoDate,
  }),
});

export const collections = { site, horaires, carte, maison, equipe, chambres, paniers, evenements, annonces, avis, legal };
