# Intent : site démo « La Longère du Lavoir »

## Pourquoi ce projet

Valérian, développeur C#/.NET freelance, démarche des commerces locaux du Morbihan (restaurants, chambres d'hôtes, producteurs avec vente à emporter). Ce site est une **démo fictive** qu'il montre aux prospects pour prouver qu'il sait livrer réservation, commande et paiement en ligne. C'est aussi son terrain d'apprentissage de Claude Code.

Le même code doit pouvoir devenir, par simple configuration, le site d'un vrai client. Chaque client doit coûter **0 € d'hébergement** (hors nom de domaine et frais Stripe), car ces commerces veulent dépenser le minimum.

## L'établissement fictif

« La Longère du Lavoir » : restaurant, trois chambres d'hôtes et paniers à emporter, dans un village breton inventé. Nom, adresse, téléphone, photos (banques libres de droits) et avis sont fictifs. Un bandeau « Site de démonstration » est visible sur toutes les pages. Aucune vraie enseigne n'est imitée.

## Utilisateurs

- **Le client du commerce** : sur mobile, souvent touriste. Il veut voir la carte, les horaires, réserver une table ou une chambre, commander un panier, en moins d'une minute.
- **Le patron** : peu à l'aise avec l'informatique. Il modifie sa carte et ses horaires, et accepte ou refuse les réservations depuis son téléphone.
- **Le prospect en rendez-vous** : regarde la démo sur la tablette de Valérian. Il doit reconnaître son métier.

## Fonctionnalités

### Pages publiques
1. Accueil : accroche, horaires, boutons Réserver / Appeler / Itinéraire, avis mis en avant
2. Carte : plats par catégorie, prix, allergènes, menu du jour
3. Réserver une table : date, créneau, couverts, coordonnées, mail de confirmation
4. Chambres : fiches, calendrier de disponibilités, réservation avec acompte Stripe
5. Paniers à emporter : catalogue, options (taille, garniture), créneau de retrait, paiement Stripe
6. Agenda : soirées à thème avec réservation de places
7. Contact et groupes : demande de devis
8. Pages légales : mentions légales, confidentialité (RGPD), CGV

### Administration
- Contenu (carte, horaires, fermetures, chambres, photos, textes) : édité dans **Pages CMS**, enregistré comme fichiers dans le dépôt
- Réservations et commandes : petite page admin protégée (liste du jour, accepter, refuser, mail automatique au client), bloquer des dates de chambres

### Transverse
- Bilingue français / anglais
- SEO local : schema.org (Restaurant, LodgingBusiness), sitemap, balises Open Graph
- Mobile d'abord, Lighthouse ≥ 90 sur mobile
- Sélecteur de thème pour la démo (crêperie, table gastronomique, ferme)
- Export iCal des chambres pour Booking / Airbnb

## Stack

| Couche | Choix |
| --- | --- |
| Site | Astro (statique), Tailwind CSS |
| Contenu | Fichiers Markdown / YAML / JSON dans le dépôt, édités avec Pages CMS (`.pages.yml`) |
| API | Azure Functions en C# (.NET 10, modèle isolé), API gérée de la Static Web App |
| Données dynamiques | Azure Cosmos DB, niveau gratuit (un compte partagé, partition par client) |
| Paiement | Stripe Checkout + webhook de confirmation ; mode test pour la démo |
| Mails | Brevo (API transactionnelle) |
| Hébergement | Azure Static Web Apps, offre gratuite |
| CI/CD | GitHub Actions générée par Static Web Apps |

## Contraintes

- Aucune donnée de carte bancaire ne transite par notre code : tout passe par Stripe Checkout.
- Secrets (Stripe, Brevo, Cosmos) uniquement dans les paramètres de l'application Azure et dans `local.settings.json` non versionné.
- Toute donnée propre à un commerce (nom, couleurs, modules activés) vit dans la configuration, jamais en dur dans le code.
- Données personnelles minimales (nom, téléphone, mail), purgées après une durée définie.
- Rester dans les quotas gratuits : 100 Go de bande passante par mois, 10 sites par abonnement, 1 000 RU/s Cosmos.

## Hors périmètre

- Caisse, gestion de stock, plan de salle
- Synchronisation bidirectionnelle avec Booking / Airbnb (seulement l'export iCal)
- Comptes clients et programme de fidélité
- Application mobile

## Étapes

1. Dépôt, CLAUDE.md, squelette Astro + Functions qui tourne en local avec la CLI Static Web Apps
2. Site vitrine statique : accueil, carte, contact, thème, mobile
3. Pages CMS branché sur le contenu
4. Réservation de table (Functions + Cosmos + mails) et page admin
5. Stripe : acompte et paniers via Checkout, webhook
6. Chambres : calendrier, blocage de dates, acompte, export iCal
7. Bilingue, SEO local, pages légales
8. Mise en ligne sur Azure Static Web Apps

La démo est présentable aux restaurants dès la fin de l'étape 4.

## Critères de réussite

- Un prospect réserve une table sur mobile en moins d'une minute pendant le rendez-vous.
- Le patron modifie un plat dans Pages CMS et le voit en ligne en moins de trois minutes.
- Un paiement Stripe en mode test confirme la commande et envoie le mail.
- Coût Azure mensuel de la démo : 0 €.
