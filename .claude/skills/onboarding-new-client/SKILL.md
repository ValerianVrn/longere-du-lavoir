---
name: onboarding-new-client
description: Décline le socle pour un vrai commerce (configuration, contenu, modules, Azure Static Web App gratuite, domaine, accès à l'espace commerçant, pages légales). À utiliser quand Valérian signe un nouveau client.
---

# Mettre en ligne le site d'un nouveau client

Aucune ligne de code ne doit changer pour un nouveau client. Si c'est nécessaire, c'est qu'un réglage manque dans la config : l'ajouter au socle d'abord.

## Workflow

```
- [ ] 1. Recueillir : nom, adresse, téléphone, mail, horaires, carte, photos, logo, couleurs, modules voulus
- [ ] 2. Créer le dépôt client à partir du socle (template GitHub)
- [ ] 3. Remplir la config : identité, couleurs, langues, modules activés, bandeau démo désactivé
- [ ] 4. Remplacer le contenu de démo par le contenu du client (dont les heures d'arrivée et de départ des chambres dans `horaires.json`)
- [ ] 4a. Icônes : remplacer `web/public/favicon.svg` par le logo du client, puis regénérer `web/public/icons/` (192 et 512 px pour Android, `apple-touch-icon.png` 180 px à coins carrés pour iPhone)
- [ ] 4b. Avis : recopier à la main 2 ou 3 avis choisis avec le client sur sa page Google (source `google`, texte non modifié, auteur en prénom ou prénom + initiale), et renseigner `avis_google_url` dans `site.json`. Pas d'API Google ni de widget (aucun traceur, et l'API Places est payante)
- [ ] 5. Pages légales (`web/src/content/legal/`, en français et en anglais) : mentions (hébergeur Microsoft Azure), confidentialité, CGV si paiement. Remplacer chaque `[à compléter]` / `[to be completed]` des mentions (SIRET, directeur de la publication) et `[médiateur à désigner]` / `[mediator to be appointed]` des CGV : le médiateur de la consommation est obligatoire pour toute vente aux particuliers (le client adhère à un médiateur et donne son nom et son site). Vérifier qu'il n'en reste aucun (`grep -rnE '\[(à compléter|to be completed|médiateur à désigner|mediator to be appointed)\]' web/src/content/legal` ne doit rien trouver), puis faire relire les textes par le client ou un juriste avant la mise en ligne : ce sont des modèles
- [ ] 6. Skill checking-local-seo, puis skill verifying-changes
- [ ] 7. DEMANDER à Valérian avant toute création de ressource Azure ou de dépôt
- [ ] 8. Static Web App (offre Free) liée au dépôt ; paramètres : Cosmos, Brevo, Stripe live, TENANT_ID, ICAL_SECRET
- [ ] 8a. Brevo : un compte gratuit par client (300 mails par jour chacun, spec 15.7), créé avec l'adresse du client ; clé API dans `BREVO_API_KEY`, expéditeur vérifié dans `MAIL_FROM`
- [ ] 8b. Stripe : dans le compte Stripe du client (mode live), une clé restreinte avec seulement **Checkout Sessions : écriture** dans `STRIPE_SECRET_KEY`, un webhook vers `https://<domaine>/api/stripe/webhook` sur `checkout.session.completed` et `checkout.session.expired`, son secret dans `STRIPE_WEBHOOK_SECRET` (détails dans `docs/deployment.md`). Clés tapées par Valérian dans les paramètres de la SWA, jamais dans le dépôt
- [ ] 8c. `ICAL_SECRET` : `openssl rand -base64 32`, une fois pour toutes ; le changer casse les liens iCal donnés à Booking et Airbnb
- [ ] 8d. Modification du contenu (onglet Contenu de `/admin`, ADR 0007) : l'App GitHub de Valérian (permissions Contents lecture/écriture, Actions lecture, Metadata lecture ; pas de webhook) installée sur **le seul dépôt du client**, ajoutée à la liste de contournement (bypass) du ruleset de la branche publiée, puis `GITHUB_APP_ID`, `GITHUB_APP_PRIVATE_KEY`, `GITHUB_REPO` (`owner/repo`) et `CONTENT_BRANCH` (`main` en production) dans les paramètres de la SWA. Étapes dans `docs/deployment.md`. Vérifier : une modification d'horaire publiée depuis `/admin` fait un commit sur la branche et apparaît « En ligne depuis … » en 2 à 3 minutes
- [ ] 9. Domaine personnalisé + vérification du HTTPS
- [ ] 10. Donner le rôle admin au commerçant (invitation SWA) : il gère ses réservations et modifie son contenu dans `/admin`
- [ ] 11. Test de bout en bout en production : réservation réelle, annulation, mail reçu
- [ ] 12. Mettre à jour la fiche Google Business avec l'URL du site
```

## Contrôle des quotas gratuits

- 10 Static Web Apps par abonnement Azure : compter les clients existants avant de créer.
- Cosmos DB : un seul compte gratuit partagé, un `tenantId` par client.
- Si un quota est atteint, s'arrêter et prévenir Valérian avec les options et leur coût.

## À remettre au client

- Le guide `docs/guide-commercant.md` : « Modifier le site », « Fermer une date », « Accepter une réservation »
- Lien /admin, et la section « Ajouter l'espace commerçant à l'écran d'accueil » du guide
- Rappel : il est propriétaire du nom de domaine et de son compte Stripe
