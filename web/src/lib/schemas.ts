import { z } from 'astro/zod';

/**
 * Content schemas: the only description of the content (ADR 0007). src/content.config.ts builds the Astro
 * collections from `contentCollections`, src/lib/demo.ts reuses some schemas for the demo themes (ADR 0006),
 * and scripts/content-schemas.ts turns them into JSON Schemas for the /admin editor and the API.
 *
 * Every field carries its French label (`title`) and, when useful, help text (`description`) with `.meta()`;
 * the build fails if one is missing. Extra keys read by the editor: `libelles` (labels of an enum, same order),
 * `multiligne` (multi-line text). Objects are strict: a field present in a file but missing from the schema fails
 * the build. `refine` rules are only checked at build time (the API checks the JSON Schema).
 *
 * No relative import here: scripts/content-schemas.ts loads this file with Node's type stripping.
 */

export const jours = ['lundi', 'mardi', 'mercredi', 'jeudi', 'vendredi', 'samedi', 'dimanche'] as const;
const joursLibelles = ['Lundi', 'Mardi', 'Mercredi', 'Jeudi', 'Vendredi', 'Samedi', 'Dimanche'];

export const allergenes = [
  'gluten', 'crustaces', 'oeufs', 'poissons', 'arachides', 'soja', 'lait',
  'fruits-a-coque', 'celeri', 'moutarde', 'sesame', 'sulfites', 'lupin', 'mollusques',
] as const;
const allergenesLibelles = [
  'Gluten', 'Crustacés', 'Œufs', 'Poissons', 'Arachides', 'Soja', 'Lait',
  'Fruits à coque', 'Céleri', 'Moutarde', 'Sésame', 'Sulfites', 'Lupin', 'Mollusques',
];

export const categories = ['menus', 'entrees', 'galettes', 'plats', 'crepes', 'desserts', 'fromages', 'boissons'] as const;
const categoriesLibelles = ['Menus et formules', 'Entrées', 'Galettes', 'Plats', 'Crêpes', 'Desserts', 'Fromages', 'Boissons'];

type Meta = { title: string; description?: string; libelles?: string[]; multiligne?: boolean };
const m = (title: string, description?: string): Meta => (description ? { title, description } : { title });

export const price = z.number().nonnegative().multipleOf(0.01);
const time = z.string().regex(/^([01]\d|2[0-3]):[0-5]\d$/, 'Heure au format HH:MM');
const isoDate = z.string().regex(/^\d{4}-\d{2}-\d{2}$/, 'Date au format AAAA-MM-JJ');
const link = z.union([z.literal(''), z.string().regex(/^(\/|https:\/\/)\S*$/, 'Lien commençant par / ou https://')]);
const httpsUrl = z.union([z.literal(''), z.url({ protocol: /^https$/ })]);
const text = (title: string, description?: string) => z.string().meta({ ...m(title, description), multiligne: true });
const required = (title: string, description?: string) => z.string().min(1).meta(m(title, description));
const requiredText = (title: string, description?: string) => z.string().min(1).meta({ ...m(title, description), multiligne: true });
const ordre = () => z.number().int().meta(m("Ordre d'affichage", 'Les plus petits nombres en premier'));
const allergenesField = () =>
  z.array(z.enum(allergenes).meta({ title: 'Allergène', libelles: allergenesLibelles })).meta(m('Allergènes'));

export const photo = z.strictObject({
  image: z.string().meta(m('Photo')),
  alt_fr: z.string().min(1).meta(m('Description de la photo', 'Pour les personnes malvoyantes')),
  alt_en: z.string().min(1).meta(m('Description de la photo (anglais)')),
});

/** Image that may be left empty; its descriptions are required once an image is set. */
export const optionalImage = z
  .strictObject({
    image: z.string().meta(m('Photo')),
    alt_fr: z.string().meta(m('Description de la photo', "Obligatoire s'il y a une photo")),
    alt_en: z.string().meta(m('Description de la photo (anglais)')),
  })
  .refine((p) => !p.image || (p.alt_fr.trim() !== '' && p.alt_en.trim() !== ''), {
    message: "Décrivez l'image en français et en anglais",
    path: ['alt_fr'],
  });

export const siteSchema = z.strictObject({
  nom: required("Nom de l'établissement"),
  accroche_fr: requiredText("Phrase d'accroche"),
  accroche_en: requiredText("Phrase d'accroche (anglais)"),
  activite_fr: required('Activités', "Ex. : Crêperie · chambres d'hôtes"),
  activite_en: required('Activités (anglais)'),
  adresse: required('Adresse'),
  code_postal: required('Code postal'),
  ville: required('Ville'),
  telephone: z.string().regex(/^\+?[\d ]+$/).meta(m('Téléphone', 'Format international : +33 2 97 00 00 00')),
  email: z.email().meta(m('E-mail de contact')),
  latitude: z.number().min(-90).max(90).meta(m('Latitude (plan)')),
  longitude: z.number().min(-180).max(180).meta(m('Longitude (plan)')),
  cuisine: required('Type de cuisine', 'Ex. : Crêperie bretonne'),
  gamme_prix: required('Gamme de prix', '€, €€ ou €€€'),
  reseaux: z
    .array(z.strictObject({ nom: required('Nom'), url: z.url().meta(m('Adresse de la page')) }))
    .meta(m('Réseaux sociaux')),
  /** Optional link to the Google page with all reviews (F4), shown under the reviews. */
  avis_google_url: httpsUrl.meta(m('Lien vers vos avis Google', 'Facultatif, https://…')),
});

const service = z
  .strictObject({
    service: z.enum(['midi', 'soir']).meta({ title: 'Service', libelles: ['Midi', 'Soir'] }),
    debut: time.meta(m('Ouverture')),
    fin: time.meta(m('Fermeture')),
    derniere_arrivee: time.meta(m('Dernière réservation possible')),
    pas_minutes: z.literal([15, 30]).meta({ title: 'Écart entre deux créneaux (min)', libelles: ['15 minutes', '30 minutes'] }),
    /** Covers for the whole service (lunch or dinner), shared by all its arrival slots (spec 15.1). */
    capacite: z.number().int().positive().meta(m('Couverts', 'Pour tout le service (midi ou soir), tous créneaux confondus')),
  })
  .refine((s) => s.debut <= s.derniere_arrivee && s.derniere_arrivee < s.fin, {
    message: 'Début ≤ dernière arrivée < fin',
  });

export const horairesSchema = z.strictObject({
  jours: z
    .array(
      z.strictObject({
        jour: z.enum(jours).meta({ title: 'Jour', libelles: joursLibelles }),
        services: z.array(service).max(2).meta(m('Services', 'Aucun service : fermé ce jour-là')),
      }),
    )
    .length(7)
    .refine((j) => j.every((d, i) => d.jour === jours[i]), 'Les sept jours, du lundi au dimanche')
    .meta(m('Semaine', 'Du lundi au dimanche')),
  fermetures: z
    .array(
      z.strictObject({
        date: isoDate.meta(m('Date')),
        motif_fr: required('Motif', 'Ex. : congés'),
        motif_en: required('Motif (anglais)'),
      }),
    )
    .meta(m('Fermetures exceptionnelles')),
  /** Takeaway pickup slots (P5), shared by every basket. Closures apply too. */
  retrait: z
    .strictObject({
      jours: z.array(z.enum(jours).meta({ title: 'Jour', libelles: joursLibelles })).meta(m('Jours de retrait')),
      debut: time.meta(m('Premier retrait')),
      fin: time.meta(m('Fin des retraits')),
      pas_minutes: z.literal([15, 30, 60]).meta({ title: "Durée d'un créneau (min)", libelles: ['15 minutes', '30 minutes', '60 minutes'] }),
      commandes_par_creneau: z.number().int().positive().meta(m('Commandes par créneau')),
    })
    .refine((r) => r.debut < r.fin, { message: 'Début avant fin' })
    .meta(m('Retrait des paniers à emporter')),
  /** Room check-in (from) and check-out (by) times, the same for every room (D7). */
  chambres: z
    .strictObject({ arrivee: time.meta(m('Arrivée à partir de')), depart: time.meta(m('Départ avant')) })
    .meta(m('Arrivée et départ des chambres', 'Les mêmes pour toutes les chambres')),
  /** Most covers in one table booking; larger groups ask for a quote (spec 15.1). */
  couverts_max: z
    .number()
    .int()
    .positive()
    .meta(m('Personnes au maximum par réservation de table', 'Au-delà : demande de devis')),
});

export const carteSchema = z.strictObject({
  titre_fr: required('Nom du plat'),
  titre_en: required('Nom du plat (anglais)'),
  description_fr: text('Description'),
  description_en: text('Description (anglais)'),
  prix: price.meta(m('Prix (€)')),
  categorie: z.enum(categories).meta({ title: 'Catégorie', libelles: categoriesLibelles }),
  allergenes: allergenesField(),
  menu_du_jour: z.boolean().meta(m('Menu du jour', 'Mis en avant')),
  /** Optional photo, shown in the home page's cuisine section (F2). */
  photo: optionalImage.meta(m('Photo du plat', "Facultatif, montrée sur l'accueil")),
  ordre: ordre(),
});

export const maisonSchema = z.strictObject({
  titre_fr: required('Titre'),
  titre_en: required('Titre (anglais)'),
  paragraphes_fr: z.array(z.string().min(1).meta({ title: 'Paragraphe', multiligne: true })).min(1).meta(m('Paragraphes')),
  paragraphes_en: z.array(z.string().min(1).meta({ title: 'Paragraphe (anglais)', multiligne: true })).min(1).meta(m('Paragraphes (anglais)')),
  /** Large photo at the top of the home page. */
  photo_accueil: photo.meta(m("Grande photo en haut de l'accueil")),
  photos: z.array(photo).meta(m('Photos')),
  cuisine_titre_fr: required('Titre « En cuisine »'),
  cuisine_titre_en: required('Titre « En cuisine » (anglais)'),
  cuisine_texte_fr: requiredText('Texte « En cuisine »'),
  cuisine_texte_en: requiredText('Texte « En cuisine » (anglais)'),
});

export const equipeSchema = z.strictObject({
  nom: required('Prénom ou nom'),
  role_fr: required('Rôle'),
  role_en: required('Rôle (anglais)'),
  texte_fr: requiredText('Présentation'),
  texte_en: requiredText('Présentation (anglais)'),
  photo: photo.meta(m('Portrait')),
  ordre: ordre(),
});

export const chambresSchema = z.strictObject({
  titre_fr: required('Nom de la chambre'),
  titre_en: required('Nom de la chambre (anglais)'),
  description_fr: requiredText('Description'),
  description_en: requiredText('Description (anglais)'),
  capacite: z.number().int().positive().meta(m('Personnes au maximum', 'Limite la réservation en ligne')),
  prix_nuit: price.positive().meta(m('Prix de la nuit (€)')),
  acompte_pct: z.number().int().min(0).max(100).meta(m('Acompte à la réservation (%)')),
  lit_fr: required('Lit', 'Ex. : Lit 160'),
  lit_en: required('Lit (anglais)'),
  equipements_fr: z.array(required('Équipement')).meta(m('Équipements')),
  equipements_en: z.array(required('Équipement (anglais)')).meta(m('Équipements (anglais)')),
  photos: z.array(photo).min(1).meta(m('Photos')),
  ordre: ordre(),
});

export const paniersSchema = z
  .strictObject({
    titre_fr: required('Nom du produit'),
    titre_en: required('Nom du produit (anglais)'),
    description_fr: text('Description'),
    description_en: text('Description (anglais)'),
    prix: price.positive().meta(m('Prix (€)')),
    /** Name of the choice shown above the option chips (e.g. "Garniture"); empty when there is no option. */
    options_titre_fr: z.string().meta(m('Nom du choix', "S'il y a des options (ex. : Garniture, Taille)")),
    options_titre_en: z.string().meta(m('Nom du choix (anglais)')),
    options: z
      .array(
        z.strictObject({
          nom_fr: required('Option'),
          nom_en: required('Option (anglais)'),
          supplement: price.meta(m('Supplément (€)')),
          epuise: z.boolean().default(false).meta(m('Épuisé pour le moment')),
        }),
      )
      .meta(m('Options au choix', 'Le client en choisit une')),
    delai_commande_h: z.number().int().nonnegative().meta(m('Délai de commande (h)', 'Commander au moins … heures avant le retrait')),
    photo: photo.meta(m('Photo')),
    ordre: ordre(),
  })
  .refine((p) => p.options.length === 0 || (p.options_titre_fr.trim() !== '' && p.options_titre_en.trim() !== ''), {
    message: 'options_titre_fr and options_titre_en are required when the product has options',
    path: ['options_titre_fr'],
  });

/**
 * Festive menu (I7: Christmas, Valentine's Day…), shown as a section of the menu page from `debut` to `fin` included,
 * filtered in the browser too. Its anchor on the menu page is the file name (`/carte#menu-de-noel`).
 */
export const menuFeteSchema = z
  .strictObject({
    titre_fr: required('Nom du menu', 'Ex. : Menu de Noël'),
    titre_en: required('Nom du menu (anglais)'),
    /** Short text, e.g. the days it is served. */
    description_fr: z.string().meta(m('Texte court', 'Ex. : servi midi et soir du 18 au 31 décembre')),
    description_en: z.string().meta(m('Texte court (anglais)')),
    prix: price.positive().meta(m('Prix par personne (€)')),
    plats: z
      .array(
        z.strictObject({
          nom_fr: required('Plat'),
          nom_en: required('Plat (anglais)'),
          allergenes: allergenesField(),
        }),
      )
      .min(1)
      .meta(m('Plats', "Dans l'ordre du repas")),
    debut: isoDate.meta(m('Afficher sur la carte à partir du')),
    fin: isoDate.meta(m("Afficher jusqu'au (inclus)")),
  })
  .refine((f) => f.fin >= f.debut, { message: 'La date de fin doit suivre la date de début', path: ['fin'] });

export const evenementsSchema = z.strictObject({
  titre_fr: required('Nom de la soirée'),
  titre_en: required('Nom de la soirée (anglais)'),
  description_fr: text('Description'),
  description_en: text('Description (anglais)'),
  date: isoDate.meta(m('Date')),
  heure: time.meta(m('Heure de début')),
  places: z.number().int().positive().meta(m('Nombre de places')),
  prix: price.meta(m('Prix par personne (€)', '0 = gratuit')),
  /** Optional photo or flyer (F13); the descriptions are required once there is an image. */
  image: optionalImage.meta(m('Affiche ou photo', 'Facultatif')),
  ordre: ordre(),
});

/** Home page banner (F3), shown from `debut` to `fin` included, filtered in the browser too. */
export const annoncesSchema = z
  .strictObject({
    titre_fr: required('Titre', 'En gras'),
    titre_en: required('Titre (anglais)'),
    texte_fr: z.string().meta(m('Texte')),
    texte_en: z.string().meta(m('Texte (anglais)')),
    /** Optional link, a page of the site ("/carte") or a full address ("https://…"). */
    lien_fr: link.meta(m('Lien', 'Facultatif : une page du site comme /carte, ou une adresse https://')),
    lien_en: link.meta(m('Lien (anglais)', 'Ex. : /en/menu')),
    /** Shows a "Book a table" link next to the banner (I7). */
    reserver: z.boolean().meta(m('Lien « Réserver une table »', 'Ajouté à côté du bandeau')),
    debut: isoDate.meta(m('Afficher à partir du')),
    fin: isoDate.meta(m("Afficher jusqu'au (inclus)")),
  })
  .refine((a) => a.fin >= a.debut, { message: 'La date de fin doit suivre la date de début', path: ['fin'] });

/** Credits of the photos that need one (F2): author, licence and source page, listed on the legal notice. */
export const creditsSchema = z.strictObject({
  photos: z
    .array(
      z.strictObject({
        image: z.string().regex(/^\/images\/[^/]+$/, 'Chemin /images/<fichier>').meta(m('Fichier de la photo', 'Ex. : /images/lavoir.jpg')),
        titre: required('Titre de la photo'),
        auteur: required('Auteur'),
        licence: required('Licence', 'Ex. : CC BY-SA 4.0'),
        licence_url: httpsUrl.meta(m('Lien vers la licence')),
        /** Empty for an image with no source page (an AI-generated portrait). */
        source_url: httpsUrl.meta(m("Page d'origine de la photo", 'Vide pour une image générée')),
      }),
    )
    .meta(m('Photos à créditer', 'Laissez vide pour vos propres photos')),
});

export const avisSchema = z.strictObject({
  avis: z
    .array(
      z.strictObject({
        auteur: required('Auteur'),
        note: z.number().int().min(1).max(5).meta(m('Note (1 à 5)')),
        texte_fr: requiredText('Texte'),
        texte_en: requiredText('Texte (anglais)'),
        /** Where the review comes from (F4): "google" for a review copied by hand from the Google page, "fictif" for the demo. */
        source: z.enum(['google', 'fictif']).meta({
          title: "Source de l'avis",
          libelles: ['Avis Google (copié depuis votre page Google)', 'Avis fictif (site de démonstration)'],
        }),
      }),
    )
    .meta(m('Avis')),
});

/** Legal pages (P8): one file per page, ids fixed (mentions, confidentialite, cgv). Paragraphs separated by line breaks. */
export const legalSchema = z.strictObject({
  titre_fr: required('Titre'),
  titre_en: required('Titre (anglais)'),
  intro_fr: text('Introduction'),
  intro_en: text('Introduction (anglais)'),
  sections: z
    .array(
      z.strictObject({
        titre_fr: required('Titre de la rubrique'),
        titre_en: required('Titre de la rubrique (anglais)'),
        texte_fr: requiredText('Texte', 'Un paragraphe par ligne'),
        texte_en: requiredText('Texte (anglais)'),
      }),
    )
    .meta(m('Rubriques')),
  mis_a_jour: isoDate.meta(m('Dernière mise à jour')),
});

/**
 * Every collection the merchant edits in /admin: French label, kind and path under src/content.
 * `fichier`: one JSON file; `dossier`: one JSON file per entry, named from its French title.
 * `fixe`: entries can be edited, not added or removed (their ids are routes). `resume`: fields shown in the list.
 */
export interface ContentCollection {
  titre: string;
  type: 'fichier' | 'dossier';
  chemin: string;
  schema: z.ZodType;
  resume?: string[];
  tri?: string;
  fixe?: boolean;
}

export const contentCollections = {
  site: { titre: "Informations de l'établissement", type: 'fichier', chemin: 'site.json', schema: siteSchema },
  horaires: { titre: 'Horaires et fermetures', type: 'fichier', chemin: 'horaires.json', schema: horairesSchema },
  annonces: { titre: "Annonces (bandeau de l'accueil)", type: 'dossier', chemin: 'annonces', schema: annoncesSchema, resume: ['titre_fr', 'debut', 'fin'], tri: 'debut' },
  evenements: { titre: 'Agenda des soirées', type: 'dossier', chemin: 'evenements', schema: evenementsSchema, resume: ['titre_fr', 'date', 'places'], tri: 'date' },
  carte: { titre: 'La carte', type: 'dossier', chemin: 'carte', schema: carteSchema, resume: ['titre_fr', 'categorie', 'prix'], tri: 'ordre' },
  menus_fetes: { titre: 'Menus de fête (Noël, Saint-Valentin…)', type: 'dossier', chemin: 'menus-fetes', schema: menuFeteSchema, resume: ['titre_fr', 'debut', 'fin'], tri: 'debut' },
  paniers: { titre: 'Paniers à emporter', type: 'dossier', chemin: 'paniers', schema: paniersSchema, resume: ['titre_fr', 'prix'], tri: 'ordre' },
  chambres: { titre: 'Chambres', type: 'dossier', chemin: 'chambres', schema: chambresSchema, resume: ['titre_fr', 'prix_nuit'], tri: 'ordre' },
  maison: { titre: "La maison (textes de l'accueil)", type: 'fichier', chemin: 'maison.json', schema: maisonSchema },
  equipe: { titre: "L'équipe", type: 'dossier', chemin: 'equipe', schema: equipeSchema, resume: ['nom', 'role_fr'], tri: 'ordre' },
  avis: { titre: 'Avis mis en avant', type: 'fichier', chemin: 'avis.json', schema: avisSchema },
  credits: { titre: 'Crédits photos', type: 'fichier', chemin: 'credits.json', schema: creditsSchema },
  legal: { titre: 'Pages légales', type: 'dossier', chemin: 'legal', schema: legalSchema, resume: ['titre_fr', 'mis_a_jour'], fixe: true },
} satisfies Record<string, ContentCollection>;
