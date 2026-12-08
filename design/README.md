# Maquette validée : La Longère du Lavoir

Validée par Valérian le 8 décembre 2026. Canvas Claude Design : https://claude.ai/artifact/1qT5ryn1P8rjRFwKqBEUMi (privé à Valérian).

Ce dossier remplace les sections 7 (écrans et UX) et 8 (identité visuelle) de `spec.md`. Les fichiers `*.dc.html` sont la source de vérité visuelle : HTML + styles inline + une classe JS (`renderVals()`) qui contient les données d'exemple et les règles d'interaction. Ce ne sont pas des composants à copier tels quels : on les traduit en pages et composants Astro + Tailwind, avec des îlots pour les parties interactives.

## Écrans (mobile d'abord, 390 px)

| Fichier | Page Astro cible | Îlot interactif | Notes |
| --- | --- | --- | --- |
| `Main.dc.html` | `/` | aucun (statique) | Page « lieu » : hero photo + carte flottante (Réserver / Appeler / Itinéraire), La maison, L'équipe, En cuisine (4 plats + menu du jour), chambres en défilement horizontal, paniers, avis, pied de page avec plan |
| `Carte.dc.html` | `/carte` | aucun | Ancres par catégorie, menu du jour mis en avant, allergènes en texte sous chaque plat |
| `Reserver.dc.html` | `/reserver` | formulaire complet | 1 écran : jour (6 puces), heure (midi/soir, créneaux complets barrés et désactivés), couverts (stepper 1–12), coordonnées, **demandes particulières** (4 puces + texte libre, facultatif). Écran « Demande envoyée » avec récapitulatif |
| `Chambre.dc.html` | `/chambres/[slug]` | calendrier + récap | Calendrier mensuel lundi en premier, nuits prises barrées, sélection arrivée puis départ (départ possible le jour d'une nuit prise), récap nuits × prix, acompte 30 %, solde, bouton « Payer l'acompte » vers Stripe Checkout |
| `Panier.dc.html` | `/paniers/panier` | panier | Lignes avec quantité, jour + créneau de retrait (complet barré), coordonnées, total, bouton « Payer » vers Stripe Checkout, date limite de commande affichée |
| `Admin.dc.html` | `/admin` | liste | Demandes du jour triées par heure, types Table / Arrivée chambre / Panier. Accepter / Refuser → confirmation inline (« Oui, accepter » / « Annuler ») → statut « Acceptée · e-mail envoyé ». Compteur « N demandes à traiter » en `aria-live` |
| `Themes.dc.html` | (aucune) | | Planche de comparaison des 3 thèmes, pour la démo commerciale |

Tous les écrans portent le bandeau « Site de démonstration · établissement fictif » avec le sélecteur de thème (affiché seulement si `demo = true`).

## Thèmes (jetons à mettre dans `site.config.ts`)

| Jeton | crêperie | gastro | ferme |
| --- | --- | --- | --- |
| bg | #FBF6EE | #141517 | #F2F0E6 |
| surface | #FFFFFF | #1F2023 | #FFFFFF |
| ink | #22201C | #F3EFE7 | #1E2A1B |
| muted | #5E554B | #B9B2A6 | #515C4B |
| accent | #1F4E79 | #CDAA6E | #3D6B33 |
| onAccent | #FFFFFF | #16130E | #FFFFFF |
| soft | #E3ECF5 | #2A2925 | #E1E8D6 |
| line | #E4DACB | #38372F | #D8D5C4 |
| fieldLine (bord des champs) | #8A8175 | #8A8478 | #7D8573 |
| photo (fond des emplacements) | #E2D5C0 | #2E2C28 | #D6CEB2 |
| police titres | Bricolage Grotesque 700 | Cormorant Garamond 600 | Young Serif 400 |
| rayon | 14px | 4px | 10px |

Police du texte : Inter (400–700) pour les trois. En production, polices **auto-hébergées** (la maquette utilise Google Fonts pour aller vite).

Le contenu change aussi selon le thème (accroche, histoire, rôles de l'équipe, carte, paniers) : voir les objets `CONTENT`, `CARTES` et `BASKETS` dans les fichiers. Ils servent de jeu d'essai pour les collections de contenu.

## Règles UX tirées de la maquette

- Cibles tactiles ≥ 44 px (boutons principaux 52 px, puces 48 px).
- Contraste WCAG AA vérifié sur les jetons ci-dessus (texte ≥ 4,5:1).
- Un seul appel à l'action principal par écran, couleur `accent`.
- Indisponible = barré **et** désactivé, avec `aria-label` « complet » (jamais la couleur seule).
- Vrais éléments de formulaire : `<button>`, `<a href>`, `<label>` + `<input>`, `aria-pressed` sur les puces.
- Pas de faux status bar, pas d'emoji.

## Impacts sur spec.md

- Section 5.2 : ajouter `demandesParticulieres` (liste de tags) et `note` (texte libre, ≤ 500 caractères) aux réservations de table. Ces données peuvent révéler une information de santé (allergie) : à couvrir dans la section RGPD.
- Section 5.1 : ajouter les collections `equipe` (nom, rôle, texte, photo) et `maison` (titre, paragraphes, photos), plus les noms des chambres (Lavandière, Meunier, Pommeraie).
- Sections 7 et 8 : remplacer par un renvoi vers ce dossier.

## Encore à faire

- Photos : uniquement des emplacements légendés pour l'instant (Valérian les fournira plus tard, banques libres de droits).
- Écrans non maquettés : liste des chambres, catalogue des paniers, agenda, contact/groupes, merci, légal, 404, version anglaise.
