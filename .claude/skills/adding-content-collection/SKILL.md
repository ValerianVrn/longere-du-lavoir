---
name: adding-content-collection
description: Ajoute ou modifie un type de contenu éditable par le commerçant (carte, horaires, chambres, paniers, événements) en gardant alignés le schéma Zod, ses libellés français (éditeur de /admin) et les traductions. À utiliser dès qu'un contenu doit être modifiable sans développeur.
---

# Ajouter un contenu éditable (Astro + éditeur de /admin)

Le contenu vit dans `web/src/content/` (JSON, ADR 0001) et s'édite dans l'espace commerçant (`/admin` → Contenu, ADR 0007). Le schéma Zod de `web/src/lib/schemas.ts` est la seule description du contenu : le build en tire les JSON Schemas utilisés par le formulaire et par l'API (`api/content-schemas.json`).

## Workflow

```
- [ ] 1. Définir les champs (nom, type, obligatoire, fr/en) dans le spec
- [ ] 2. Schéma Zod dans web/src/lib/schemas.ts, chaque champ avec .meta({ title, description? }) en français
- [ ] 3. Entrée dans contentCollections (titre, type fichier/dossier, chemin, resume, tri) puis collection dans web/src/content.config.ts
- [ ] 4. Fichier d'exemple pour la démo dans web/src/content/<collection>/
- [ ] 5. Libellés d'interface du site dans web/src/i18n/fr.json et en.json
- [ ] 6. Utiliser la collection dans la page (getCollection / getEntry)
- [ ] 7. npm run build (réécrit api/content-schemas.json : le committer), puis le skill verifying-changes
```

## Règles

- Libellés (`title`) en français simple, pensés pour un restaurateur : « Prix (€) », pas « price ». L'unité entre parenthèses s'affiche à côté du champ. L'aide (`description`) reprend les exemples : « Ex. : Lit 160 ».
- Liste fermée : `z.enum([...]).meta({ title, libelles: [...] })`, libellés dans le même ordre que les valeurs. Texte sur plusieurs lignes : `multiligne: true`.
- Champs traduisibles en paire : `titre_fr` / `titre_en`, `description_fr` / `description_en` (affichés côte à côte sur ordinateur).
- Prix en nombre (euros, deux décimales), jamais en texte.
- Allergènes : liste fermée (les 14 allergènes réglementaires), pas de texte libre.
- Images : objet `{ image, alt_fr, alt_en }` (`photo` ou `optionalImage`), descriptions obligatoires.
- Pas d'import relatif dans `schemas.ts` (le script de build le charge avec Node).
- Les règles `refine` ne sont vérifiées qu'au build : préférer une contrainte exprimable en JSON Schema (`z.literal([15, 30])` plutôt qu'un `refine`) pour que l'API et le formulaire la vérifient aussi.
- Un champ renommé casse le contenu existant : migrer les fichiers d'exemple dans le même commit.

## Exemple

```ts
export const carteSchema = z.strictObject({
  titre_fr: z.string().min(1).meta({ title: 'Nom du plat' }),
  titre_en: z.string().min(1).meta({ title: 'Nom du plat (anglais)' }),
  prix: price.meta({ title: 'Prix (€)' }),
  categorie: z.enum(categories).meta({ title: 'Catégorie', libelles: ['Menus et formules', 'Entrées', '…'] }),
});
```

## Vérification

Le build échoue si un fichier ne respecte pas le schéma ou si un champ n'a pas de libellé français : c'est voulu. Le corriger, ne jamais assouplir le schéma pour faire passer le build.
