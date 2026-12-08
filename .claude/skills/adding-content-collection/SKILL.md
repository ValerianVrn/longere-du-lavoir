---
name: adding-content-collection
description: Ajoute ou modifie un type de contenu éditable par le commerçant (carte, horaires, chambres, paniers, événements) en gardant alignés le schéma Astro, .pages.yml et les traductions. À utiliser dès qu'un contenu doit être modifiable sans développeur.
---

# Ajouter un contenu éditable (Astro + Pages CMS)

Le contenu vit dans `web/src/content/` et s'édite dans Pages CMS. Trois fichiers doivent toujours rester alignés.

## Workflow

```
- [ ] 1. Définir les champs (nom, type, obligatoire, fr/en) dans le spec
- [ ] 2. Schéma Zod dans web/src/content.config.ts
- [ ] 3. Déclaration dans .pages.yml (mêmes champs, mêmes noms)
- [ ] 4. Fichier d'exemple pour la démo dans web/src/content/<collection>/
- [ ] 5. Libellés d'interface dans web/src/i18n/fr.json et en.json
- [ ] 6. Utiliser la collection dans la page (getCollection / getEntry)
- [ ] 7. Lancer le skill verifying-changes
```

## Règles

- Libellés `.pages.yml` en français simple, pensés pour un restaurateur : « Prix (€) », pas « price ».
- Champs traduisibles en paire : `titre_fr` / `titre_en`, `description_fr` / `description_en`.
- Prix en nombre (euros, deux décimales), jamais en texte.
- Allergènes : liste fermée (les 14 allergènes réglementaires), pas de texte libre.
- Images : champ `image` avec `alt_fr` / `alt_en` obligatoires.
- Un champ renommé casse le contenu existant : migrer les fichiers d'exemple dans le même commit.

## Exemple .pages.yml

```yaml
content:
  - name: carte
    label: La carte
    type: collection
    path: web/src/content/carte
    format: yaml-frontmatter
    fields:
      - { name: titre_fr, label: Nom du plat, type: string, required: true }
      - { name: titre_en, label: Nom du plat (anglais), type: string }
      - { name: prix, label: Prix (€), type: number, required: true }
      - name: categorie
        label: Catégorie
        type: select
        options: { values: [Entrées, Plats, Desserts, Boissons] }
```

## Vérification

Le build Astro échoue si un fichier ne respecte pas le schéma : c'est voulu. Le corriger, ne jamais assouplir le schéma pour faire passer le build.
