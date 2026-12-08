---
name: checking-local-seo
description: Contrôle et corrige le référencement local, l'accessibilité et la performance mobile d'une page (JSON-LD schema.org, balises, sitemap, hreflang, Lighthouse). À utiliser après la création ou la refonte d'une page publique et avant une mise en ligne.
---

# Vérifier le SEO local et la performance

## Checklist par page

```
- [ ] title unique (< 60 caractères) avec ville et activité ; meta description (< 155)
- [ ] Un seul h1, hiérarchie de titres sans saut
- [ ] JSON-LD adapté : Restaurant, LodgingBusiness, Event ou Product, généré depuis le contenu
- [ ] Adresse, téléphone, horaires identiques à la fiche Google Business (même format)
- [ ] hreflang fr / en et x-default ; balise canonical
- [ ] Open Graph : og:title, og:description, og:image (1200×630)
- [ ] Images : alt renseigné, dimensions fixées, format moderne, lazy hors écran
- [ ] Liens tel: et itinéraire Google Maps sur mobile
- [ ] Lighthouse mobile : Performance, Accessibilité, SEO ≥ 90
```

## Checklist du site

```
- [ ] sitemap.xml (@astrojs/sitemap) avec les deux langues
- [ ] robots.txt ; pages /admin exclues et en noindex
- [ ] Page 404 utile (liens vers carte, réservation, contact)
```

## Lancer Lighthouse

```bash
npx lighthouse http://localhost:4280 --preset=perf --form-factor=mobile --only-categories=performance,accessibility,seo --output=json --output-path=./lighthouse.json
```

Lire les audits en échec, corriger, relancer. Ne pas commiter `lighthouse.json`.

## Exemple JSON-LD (Restaurant)

```json
{
  "@context": "https://schema.org",
  "@type": "Restaurant",
  "name": "La Longère du Lavoir",
  "servesCuisine": "Bretonne",
  "priceRange": "€€",
  "telephone": "+33 2 00 00 00 00",
  "address": { "@type": "PostalAddress", "addressLocality": "…", "postalCode": "…", "addressCountry": "FR" },
  "openingHoursSpecification": [],
  "acceptsReservations": "True"
}
```
