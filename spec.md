# Spec : site démo « La Longère du Lavoir »

Version 2, 8 décembre 2026. Sources : `intent.md` et la maquette validée dans `design/` (Claude Design). Rédigé selon le skill `writing-spec`.

## 0. Résumé

Le livrable est un site statique Astro bilingue, avec une API Azure Functions en C# (.NET 10, modèle isolé) gérée par Azure Static Web Apps (offre Free). Les données transactionnelles sont dans Cosmos DB (niveau gratuit) et le contenu éditorial dans Git, édité avec Pages CMS. Les paiements passent par Stripe Checkout.

Trois points de vigilance bloquent la validation et sont détaillés en section 12 :

1. La politique de sécurité est la section 9, validée le 8 décembre 2026. L'identité visuelle et l'UX viennent de la maquette validée (`design/`).
2. L'offre Free ne donne ni SLA ni déclencheurs non HTTP. Ce spec contourne la seconde limite, mais pas la première.
3. Pour se connecter à l'admin, le commerçant a besoin d'un compte Microsoft ou GitHub.

## 1. État du code existant

Le dépôt `longere-du-lavoir` contient seulement `intent.md`, ce spec, la maquette exportée (`design/`), `.gitignore` et 8 skills (`.claude/skills/`). Il n'y a encore aucun code : « intégrer au code existant » revient donc à **poser le socle**. Ce spec fixe les conventions de structure que les skills supposent.

**Référentiels appliqués**

| Domaine | Source utilisée | Statut |
| --- | --- | --- |
| Conception, exigences | skill `writing-spec` | existant |
| API, sécurité des données | skills `creating-api-endpoint`, `integrating-stripe-checkout` | existant |
| Réservations | skill `implementing-booking` | existant |
| Contenu éditable | skill `adding-content-collection` | existant |
| SEO, accessibilité, performance | skill `checking-local-seo` | existant |
| Vérification | skill `verifying-changes` | existant |
| Identité visuelle | maquette Claude Design, `design/README.md` (thèmes et jetons) | validé |
| Politique de sécurité | section 9 de ce spec | validé |
| Standards UX | maquette Claude Design, `design/README.md` (règles UX) | validé |

## 2. Périmètre

**Inclus** : les 8 pages publiques et l'administration décrites dans intent.md, en français et en anglais, déployées sur une Static Web App Free, pour un seul tenant (`demo`) mais avec un code multi-tenant.

**Exclus** (repris d'intent.md) : caisse, stock, plan de salle, synchronisation bidirectionnelle Booking/Airbnb, comptes clients, fidélité, application mobile. Également exclus de la v1 : bons cadeaux, newsletter, avis saisis par les clients (les avis affichés sont du contenu fictif).

## 3. Architecture

```
Navigateur (mobile)
  │
  ├── Pages statiques Astro  ←  build GitHub Actions  ←  commit Git  ←  Pages CMS (commerçant)
  │
  └── /api/*  →  Azure Functions managées (.NET 10 isolé, HTTP uniquement)
                   ├── Cosmos DB (niveau gratuit, partition /tenantId, TTL)
                   ├── Stripe Checkout (création de session) ← webhook Stripe
                   └── Brevo (mails transactionnels)
```

**Structure du dépôt**

```
web/                    Astro, TypeScript strict, Tailwind
  src/content/          collections éditées par Pages CMS
  src/content.config.ts schémas Zod
  src/i18n/fr.json, en.json
  src/pages/            routes publiques (fr à la racine, en sous /en/) + /admin
  src/components/islands/  îlots interactifs (formulaires, calendrier, panier)
  site.config.ts        identité du tenant, modules, thème
api/                    Functions .NET 10 isolé
  Functions/            une fonction par fichier, HTTP fines
  Services/             logique métier pure
  Infrastructure/       Cosmos, Stripe, Brevo (interfaces + implémentations)
api.Tests/              xUnit
.pages.yml
staticwebapp.config.json  (platform.apiRuntime = "dotnet-isolated:10.0")
swa-cli.config.json
```

**Choix vérifiés**
- .NET 10 isolé est supporté par les API gérées (`dotnet-isolated:10.0`). Le support de .NET 8 et 9 s'est terminé le 10 novembre 2026 ([runtimes](https://learn.microsoft.com/azure/static-web-apps/languages-runtimes)).
- Les API gérées n'acceptent que des déclencheurs HTTP et n'offrent ni identité managée ni références Key Vault ([API Functions](https://learn.microsoft.com/azure/static-web-apps/apis-functions)).

## 4. Exigences

### 4.1 Site public

| Id | En tant que | Je veux | Critère d'acceptation |
| --- | --- | --- | --- |
| P1 | visiteur | voir l'accueil | accroche, horaires du jour, boutons Réserver / Appeler (`tel:`) / Itinéraire, 3 avis ; bandeau « Site de démonstration » visible |
| P2 | visiteur | consulter la carte | plats groupés par catégorie, prix en €, allergènes (liste des 14), menu du jour s'il existe |
| P3 | visiteur | réserver une table | un écran : jour (6 puces), créneau midi/soir (complets barrés et désactivés), couverts (1 à `couverts_max`, 12 dans la démo, modifiable ; capacité `capacite` par service midi ou soir, tous créneaux confondus, spec 15.1), coordonnées, demandes particulières facultatives (3 puces : chaise haute, poussette, fauteuil roulant, + note) ; pas de puce allergie, mais la mention « Allergie ou régime : appelez-nous » avec le lien `tel:` ; écran « Demande envoyée » et mail « demande reçue » |
| P4 | visiteur | réserver une chambre | calendrier des nuits libres, choix des dates, récapitulatif avec acompte, paiement Stripe ; mail de confirmation après paiement |
| P5 | visiteur | commander un panier | catalogue, options, créneau de retrait, panier, paiement Stripe ; commande refusée après la date limite |
| P6 | visiteur | réserver une soirée | liste des événements à venir, places restantes, réservation de N places |
| P7 | groupe | demander un devis | formulaire (date, nombre, message) ; mail au commerçant |
| P8 | visiteur | lire les pages légales | mentions, confidentialité, CGV, accessibles depuis le pied de page |
| P9 | touriste | utiliser le site en anglais | toutes les pages existent sous `/en/` ; sélecteur de langue ; mails dans la langue de la demande |
| P10 | prospect | voir plusieurs styles | sélecteur de thème (crêperie, gastronomique, ferme), actif seulement si `demo = true` |

### 4.2 Administration

| Id | En tant que | Je veux | Critère d'acceptation |
| --- | --- | --- | --- |
| A1 | commerçant | modifier ma carte, mes horaires, mes chambres, mes paniers, mes événements | formulaire Pages CMS en français ; modification en ligne en moins de 3 minutes |
| A2 | commerçant | voir les demandes du jour | `/admin` liste tables, arrivées en chambre, paniers à préparer, triés par heure |
| A3 | commerçant | accepter ou refuser une demande de table ou de soirée | un appui puis confirmation en ligne (« Oui, accepter » / « Annuler ») ; statut « Acceptée · e-mail envoyé » ; compteur « N demandes à traiter » annoncé (`aria-live`) |
| A4 | commerçant | bloquer des dates de chambre | dates bloquées non proposées dans le calendrier public, et exportées comme occupées (« Indisponible ») dans le flux iCal pour que Booking et Airbnb ne les vendent pas (décision du 9 décembre 2026) |
| A5 | commerçant | fermer exceptionnellement | une fermeture saisie dans Pages CMS retire les créneaux concernés |
| A6 | Valérian | réinitialiser la démo | une route admin purge les données du tenant `demo` et recharge un jeu d'essai |

### 4.3 Transverse

| Id | Exigence | Critère d'acceptation |
| --- | --- | --- |
| T1 | Performance mobile | Lighthouse mobile ≥ 90 en Performance, Accessibilité et SEO sur chaque page publique |
| T2 | SEO local | JSON-LD Restaurant, LodgingBusiness, Event, Product ; sitemap bilingue ; hreflang ; `/admin` en noindex |
| T3 | Coût | facture Azure mensuelle de 0 € pour la démo |
| T4 | Export iCal | `/api/chambres/{id}/calendar.ics` valide (importable dans Google Agenda) |

## 5. Modèle de données

### 5.1 Contenu (Git, Pages CMS)

| Collection | Fichier | Champs principaux |
| --- | --- | --- |
| site | `content/site.yml` | nom, adresse, téléphone, email, coordonnées GPS, réseaux, `demo` (bool) |
| horaires | `content/horaires.yml` | par jour : services (`midi`, `soir`), heure début/fin, pas en minutes, capacité en couverts pour tout le service ; nombre maximal de couverts par réservation (`couverts_max`) ; fermetures exceptionnelles (date, motif) |
| carte | `content/carte/*.md` | `titre_fr/en`, `description_fr/en`, `prix`, `categorie`, `allergenes[]`, `menu_du_jour` (bool) |
| maison | `content/maison.yml` | `titre_fr/en`, paragraphes fr/en, photos |
| equipe | `content/equipe/*.md` | nom, `role_fr/en`, `texte_fr/en`, photo |
| chambres | `content/chambres/*.md` | slug (`lavandiere`, `meunier`, `pommeraie`), `titre_fr/en`, `capacite`, `prix_nuit`, `acompte_pct`, photos (+ `alt_fr/en`) |
| paniers | `content/paniers/*.md` | `titre_fr/en`, `prix`, `options[]` (nom, supplément), `delai_commande_h`, créneaux de retrait |
| evenements | `content/evenements/*.md` | `titre_fr/en`, date, heure, `places`, `prix` (0 = gratuit) |
| avis | `content/avis.yml` | auteur, note, texte, source (fictif) |
| legal | `content/legal/*.md` | mentions, confidentialité, CGV (fr/en) |

Les schémas Zod et `.pages.yml` restent alignés (skill `adding-content-collection`).

### 5.2 Transactions (Cosmos DB)

Un conteneur `bookings`, clé de partition `/tenantId`, TTL activé.

```json
{
  "id": "res_01J...",
  "tenantId": "demo",
  "type": "table | chambre | panier | evenement | devis",
  "statut": "demandee | en_attente_paiement | confirmee | refusee | annulee | expiree | nouvelle | traitee",
  "ressourceId": "chambre-bleue",
  "debut": "2026-12-20T18:30:00Z",
  "fin": "2026-12-22T10:00:00Z",
  "quantite": 4,
  "options": [],
  "demandesParticulieres": ["chaise-haute"],
  "note": "Anniversaire, table près de la fenêtre si possible",
  "montantCentimes": 4500,
  "stripeSessionId": "cs_test_...",
  "client": { "nom": "...", "telephone": "...", "email": "...", "langue": "fr" },
  "historique": [{ "statut": "demandee", "le": "...", "par": "client" }],
  "creeLe": "...",
  "ttl": 7776000
}
```

`demandesParticulieres` vient d'une liste fermée définie dans le contenu (`chaise-haute`, `poussette`, `fauteuil-roulant`). **Écart avec la maquette** : la puce « Allergie ou régime » de `design/Reserver.dc.html` est retirée (décision de Valérian du 8 décembre 2026, voir C11). `note` est facultative, limitée à 500 caractères, et effacée le lendemain de la date de réservation (voir section 9).

Un conteneur `locks`, clé `/tenantId`, sert de compteur de capacité par service de table (`table:{date}:{midi|soir}`), par créneau de retrait et par nuit, avec écriture conditionnelle par ETag (voir 6.1). Durée de conservation : `ttl` = 90 jours après la date de fin, ce qui règle la purge RGPD sans tâche planifiée.

## 6. API

Toutes les routes sont sous `/api`. Erreurs au format `ProblemDetails`. Le tenant vient de la configuration de l'application (`TENANT_ID`), jamais de la requête.

| Méthode | Route | Rôle | Entrée | Sortie | Erreurs |
| --- | --- | --- | --- | --- | --- |
| GET | `/health` | anonyme | | `{status, tenant}` | |
| GET | `/disponibilites/tables?date=` | anonyme | date | créneaux avec places restantes | 400 |
| POST | `/reservations/tables` | anonyme | date, créneau, couverts, demandes particulières, note, client | 201 + id | 400, 409 complet, 429 |
| GET | `/disponibilites/chambres/{id}?mois=` | anonyme | mois (AAAA-MM) | nuits libres | 400, 404 |
| POST | `/reservations/chambres` | anonyme | chambre, arrivée, départ, personnes (1 à `capacite`), client | 201 + id + URL Stripe | 400, 409 chevauchement, 429, 502 Stripe |
| GET | `/disponibilites/paniers` | anonyme | | jours et créneaux de retrait avec places restantes et heure limite | |
| POST | `/commandes/paniers` | anonyme | lignes (produit, quantité, option), créneau, client | 201 + id + URL Stripe | 400 (dont option épuisée), 409 délai dépassé ou créneau complet, 429, 502 Stripe |
| GET | `/disponibilites/evenements` | anonyme | | places restantes par événement | |
| POST | `/reservations/evenements` | anonyme | événement, places, client | 201 + id + statut (+ URL Stripe si payant) | 400, 409 complet, 429, 502 Stripe |
| POST | `/devis` | anonyme | date, nombre, message, client | 202 (enregistré en `devis`, mail au commerçant) | 400, 429 |
| GET | `/suivi/{id}` | anonyme, id non devinable | | statut et type, sans donnée personnelle | 404 |
| POST | `/stripe/webhook` | anonyme, signature Stripe | évènement Stripe | 200 | 400 signature, 409 écriture concurrente (Stripe réessaie) |
| GET | `/chambres/{id}/calendar.ics?token=` | anonyme, jeton HMAC dans l'URL | | text/calendar (RFC 5545) | 404 |
| GET | `/gestion/demandes?periode=&type=` | `admin` | `periode` `jour`, `demain`, `7j` ou `30j` (à partir d'aujourd'hui ; `demain` : le lendemain seul, cases du lendemain), `type` facultatif (`table`, `chambre`, `panier`, `evenement`, `devis`) | demandes de tous types de la période triées par date (devis quelle que soit la période), nombre par type, nombre à traiter, cases du jour (couverts midi et soir, arrivées en chambre, paniers à préparer) ; sans `periode` : `?date=`, demandes d'un jour | 400, 401, 403 |
| POST | `/gestion/demandes/{id}/statut` | `admin` | nouveau statut (`confirmee`, `refusee`, `annulee` ; pour un devis `traitee`, et `nouvelle` pour le remettre à traiter) | 200 | 400 transition invalide, 404, 409 |
| GET | `/gestion/devis` | `admin` | | demandes de devis, nouvelles d'abord | 401, 403 |
| GET | `/gestion/chambres` | `admin` | | chambres, blocages à venir, lien iCal | 401, 403 |
| POST | `/gestion/chambres/{id}/blocages` | `admin` | début, fin | 201 + id (débloquer : statut `annulee`) | 400, 404, 409 |
| POST | `/gestion/demo/reset` | `admin` | | 204 | 403 si `demo = false` |
| GET | `/gestion/contenu` | `admin` | | 200 `{ actif, collections: [{ id, titre, type, resume, tri, fixe, schema, fichiers: [{ fichier, sha, contenu }] }] }` | `{ actif: false }` sans application GitHub ; 502 si GitHub ne répond pas (section 16) |
| PUT | `/gestion/contenu/{collection}/{fichier}` | `admin` | `{ contenu, sha, images? }` (`sha` null et `fichier` = `nouveau` pour une nouvelle fiche, nommée d'après le titre) | 200 `{ fichier, sha, commit }` | 400 (erreurs par champ), 403, 404, 409 (modifié entre-temps ou nom pris), 503 |
| DELETE | `/gestion/contenu/{collection}/{fichier}?sha=` | `admin` | | 200 | 403 (fichier unique, pages légales), 409, 503 |
| POST | `/gestion/contenu/images?nom=` | `admin` | octets JPEG, PNG ou WebP (≤ 5 Mo) | 200 `{ chemin: "/images/…", blob }`, sans commit | 400, 503 |
| GET | `/gestion/contenu/publication?commit=` | `admin` | | 200 `{ actif, etat: en_cours \| en_ligne \| echec \| inconnu, depuis }` | |

Les routes d'administration sont sous `/gestion/*` et non `/admin/*` : l'hôte Functions réserve le préfixe `admin`. Les POST publics sont limités à 30 envois par adresse IP et par jour (429).

Les règles de rôle `admin` sont déclarées dans `staticwebapp.config.json`. Les fonctions revérifient l'en-tête `x-ms-client-principal` (défense en profondeur).

## 7. Écrans et UX

**Source de vérité : `design/` (maquette Claude Design validée le 8 décembre 2026).** `design/README.md` donne la correspondance écran → page Astro → îlot interactif et les règles UX. Les fichiers `*.dc.html` sont une référence visuelle : on les traduit en composants Astro + Tailwind, on ne les copie pas.

| Écran maquetté | Page | Îlot |
| --- | --- | --- |
| `Main.dc.html` | `/` | aucun |
| `Carte.dc.html` | `/carte` | aucun |
| `Reserver.dc.html` | `/reserver` | formulaire |
| `Chambre.dc.html` | `/chambres/[slug]` | calendrier + récapitulatif |
| `Panier.dc.html` | `/paniers/panier` | panier |
| `Admin.dc.html` | `/admin` | liste |

**Règles UX à respecter** (extrait de `design/README.md`) : cibles tactiles ≥ 44 px, contraste WCAG AA, un seul appel à l'action principal par écran, indisponible = barré **et** désactivé avec `aria-label`, vrais éléments de formulaire, `aria-pressed` sur les puces.

**Écrans non maquettés**, à construire dans le même style : liste des chambres, catalogue des paniers, agenda, contact et groupes, merci, pages légales, 404, version anglaise.

## 8. Identité visuelle

Les trois thèmes (crêperie, gastro, ferme) et leurs jetons (couleurs, polices de titre, rayons) sont dans `design/README.md`. Ils vont dans `site.config.ts`, puis Tailwind les applique. Police du texte : Inter. En production, les polices sont **auto-hébergées** : la maquette utilise Google Fonts, ce qui n'est pas acceptable en production (RGPD et performance). Les photos sont des emplacements pour l'instant : Valérian fournira des photos libres de droits, avec la source notée dans `content/credits.md`. Le bandeau « Site de démonstration · établissement fictif » et le sélecteur de thème s'affichent seulement si `demo = true`.

## 9. Sécurité et RGPD (validé le 8 décembre 2026)

| Sujet | Règle |
| --- | --- |
| Paiement | Stripe Checkout uniquement. Montants calculés côté serveur. Confirmation seulement par webhook signé, traitement idempotent (clé = id d'évènement Stripe). |
| Secrets | Paramètres d'application SWA en prod, `local.settings.json` en local (ignoré par Git). Clés Stripe de test pour la démo. |
| Authentification admin | Fournisseurs intégrés SWA + rôle `admin` attribué par invitation. |
| Isolation | `tenantId` imposé par la config, présent dans toute requête Cosmos ; un test le vérifie. |
| Abus | Champ piège (honeypot) + limitation simple par IP et par jour sur les routes publiques POST (compteur Cosmos). |
| Données personnelles | Nom, téléphone, email, langue, demandes particulières. TTL 90 jours. Jamais dans les journaux. |
| Données de santé | Aucune collecte volontaire : pas de puce allergie. Le texte d'aide de la note invite à appeler pour une allergie ou un régime. Comme la note libre peut quand même en contenir, elle est effacée à J+1 (`note` = null) et n'apparaît que dans le récapitulatif au commerçant. Voir C11. |
| Cookies | Aucun traceur. Mesure d'audience sans cookie, ou rien en v1. Pas de bandeau nécessaire. |
| Flux iCal | URL avec un jeton aléatoire par chambre ; il expose des plages occupées, sans nom de client. |
| En-têtes | CSP, HSTS, X-Content-Type-Options et Referrer-Policy dans `staticwebapp.config.json`. |

## 10. Plan de test

**Unitaires (xUnit)**, un par règle :
- capacité par service de table (tous créneaux confondus), dernière place disputée (conflit ETag → 409) ;
- nuits `[arrivée, départ[`, chevauchement, séjour à cheval sur deux mois ;
- passage à l'heure d'été ou d'hiver (Europe/Paris ↔ UTC) ;
- calcul d'acompte, prix des options recalculés ;
- transitions de statut autorisées et interdites ;
- webhook : signature invalide, évènement rejoué, session expirée ;
- toute requête de dépôt filtre sur `tenantId`.

**Bout en bout (manuel, skill `verifying-changes`)** : réserver une table sur mobile, l'accepter dans `/admin` et recevoir le mail ; payer un acompte de chambre avec la carte de test Stripe ; modifier un plat dans Pages CMS et le voir en ligne.

**Qualité** : Lighthouse mobile ≥ 90 (skill `checking-local-seo`).

## 11. Livraison par lots

| Lot | Contenu | Exigences | Démo possible |
| --- | --- | --- | --- |
| 1 | Socle : Astro + Functions + tests + CLAUDE.md, `swa start` | — | non |
| 2 | Site vitrine statique, thèmes, i18n | P1, P2, P7, P9, P10 | oui |
| 3 | Pages CMS | A1, A5 | oui |
| 4 | Réservation de table + admin + mails | P3, A2, A3, A6 | **oui, restaurants** |
| 5 | Stripe : paniers et soirées | P5, P6 | oui |
| 6 | Chambres, blocages, iCal | P4, A4, T4 | oui, chambres d'hôtes |
| 7 | SEO, légal, en-têtes de sécurité | P8, T1, T2 | oui |
| 8 | Mise en ligne SWA Free | T3 | en ligne |

## 12. Points de vigilance et contradictions

| # | Contradiction ou risque | Impact | Proposition | Décision attendue |
| --- | --- | --- | --- | --- |
| C1 | **« 0 € par client » contre attente de fiabilité.** L'offre Free n'a pas de SLA. Seule la Standard en a un, payante ([plans](https://learn.microsoft.com/azure/static-web-apps/plans)). | Une panne n'ouvre droit à rien ; risque d'image auprès d'un client. | Garder Free, sans engagement de disponibilité. | Accepté le 9 décembre 2026 (section 15) |
| C2 | **Purge RGPD et rappels contre API gérées HTTP seulement.** Pas de déclencheur planifié sans passer à un Function App séparé (offre Standard). | Pas de tâche planifiée native. | Purge par le TTL Cosmos (gratuit, automatique). Pas de rappel par mail en v1 ; si besoin, workflow GitHub Actions planifié qui appelle une route protégée. | Accepté par défaut |
| C3 | **« Le patron n'est pas informaticien » contre l'authentification SWA.** Sur l'offre Free, seuls GitHub et Microsoft Entra ID sont disponibles ; les fournisseurs personnalisés sont réservés à la Standard. | Le commerçant doit avoir un compte Microsoft ou GitHub. | Accompagner la création d'un compte Microsoft (à vérifier : connexion avec un compte Microsoft personnel). Alternative : mot de passe applicatif maison, plus de code et de risques. | Accepté le 8 décembre 2026 : authentification intégrée SWA |
| C4 | **Pages CMS : accès du commerçant.** La FAQ dit qu'on invite par email, sans préciser comment l'invité se connecte sans GitHub ([pagescms.org](https://pagescms.org/)). | Point de friction possible à l'onboarding. | Tester une invitation avec une adresse sans compte GitHub pendant le lot 3. | Sans objet : Pages CMS remplacé par l'espace commerçant (section 16) |
| C5 | **Secrets sans Key Vault.** Les API gérées n'ont ni identité managée ni Key Vault. | Les secrets sont dans les paramètres SWA, visibles pour qui a accès au portail. | Acceptable à cette échelle ; accès Azure limité à Valérian ; rotation des clés Stripe à chaque fin de contrat. | Accepté par défaut |
| C6 | **Plafonds gratuits partagés.** 1 compte Cosmos gratuit (1 000 RU/s, 25 Go) pour tous les clients ; 10 Static Web Apps par abonnement ; 100 Go de bande passante par app ([quotas](https://learn.microsoft.com/azure/static-web-apps/quotas), [Cosmos](https://learn.microsoft.com/azure/cosmos-db/free-tier)). Si le niveau gratuit Cosmos est déjà utilisé sur l'abonnement, il n'est plus disponible. | Au-delà de 10 clients, ou d'un client à fort trafic, ce n'est plus gratuit. | Vérifier dès le lot 1 que le niveau gratuit Cosmos est disponible ; alerte de consommation ; prévoir un second abonnement. | Vérifié : compte Cosmos gratuit partagé en place (ADR 0004) |
| C7 | **Mails gratuits limités.** L'offre gratuite Brevo plafonne les envois quotidiens (environ 300 par jour, de mémoire, à vérifier). | Suffisant pour la démo, mais à surveiller avec plusieurs clients. | Surveiller les envois ; vérifier le plafond exact avant le lot 4. | Une offre gratuite Brevo par client (section 15) |
| C8 | **Délai de publication du contenu.** Une modification Pages CMS déclenche un build (1 à 3 min). | Une fermeture de dernière minute n'est pas instantanée. | Acceptable (critère < 3 min). Les blocages de chambre passent par l'admin (Cosmos), donc ils sont instantanés. | Accepté par défaut |
| C9 | **Politique de sécurité absente.** L'identité visuelle et l'UX sont couvertes par la maquette, mais aucune politique de sécurité n'est écrite. | La section 9 est une proposition. | La valider, puis en faire un skill `security-policy` ou des règles de CLAUDE.md. | Section 9 validée le 8 décembre 2026 |
| C10 | **Lighthouse ≥ 90 contre Stripe et les îlots interactifs.** | Le JS du calendrier et du panier peut dégrader la performance. | Îlots chargés au besoin (`client:visible`) ; Stripe seulement sur la page hébergée Checkout, pas de script Stripe sur notre site. | Accepté par défaut |
| C11 | **Réservation en moins d'une minute contre données de santé.** La maquette proposait une puce « Allergie ou régime », qui aurait imposé un consentement explicite (art. 9 RGPD). | Résolu. | Puce retirée, invitation à appeler, note libre effacée à J+1. | Décidé par Valérian le 8 décembre 2026 |
| C12 | **Polices Google Fonts dans la maquette.** Elles transmettent l'IP du visiteur à Google. | Non conforme RGPD et plus lent. | Auto-héberger Inter, Bricolage Grotesque, Cormorant Garamond et Young Serif (licences OFL). | Accepté par défaut |
| C13 | **Clé de l'application GitHub.** L'API publie le contenu avec la clé privée d'une application GitHub, stockée dans les paramètres SWA. | Une clé divulguée permet de réécrire le contenu des dépôts où l'application est installée. | Droits minimaux (Contents en écriture, Actions en lecture), une installation par dépôt client, clé révocable depuis GitHub, jamais dans le dépôt. | Accepté le 10 décembre 2026 |

## 13. Décisions du 8 décembre 2026

1. Durée de conservation : 90 jours après la date de fin (TTL Cosmos).
2. Acompte des chambres : 30 %. Remboursé si l'annulation a lieu 7 jours ou plus avant l'arrivée, conservé ensuite. Le remboursement se fait à la main dans Stripe ; les CGV le précisent.
3. Demandes de table : toujours validées à la main par le commerçant dans `/admin`, même s'il reste de la place.
4. Niveau gratuit Cosmos DB : à vérifier avant le lot 8 (sans effet sur les lots 1 à 7).

## 14. Décisions du 9 décembre 2026

Après relecture des lots 1 à 7 et essai du site de dev. Le travail correspondant est suivi dans `docs/backlog.md`.

1. **Thèmes de démo** : chaque thème (crêperie, gastronomique, ferme) a son propre contenu (accroche, histoire, rôles de l'équipe, carte, paniers), comme dans la maquette. Uniquement quand `demo = true` ; un vrai client garde un seul jeu de contenu.
2. **Demandes de devis** : enregistrées (type `devis`, TTL 90 jours) et listées dans `/admin` avec un bouton « Marquer comme traitée ». Le commerçant reçoit toujours un mail qui lui signale la demande.
3. **Modifier sa réservation** : pas de modification en ligne. L'écran « Demande envoyée » invite à appeler ; le commerçant modifie dans `/admin`.
4. **Annulation et remboursement des achats payés** : dans le tableau de bord Stripe, pas dans `/admin`.
5. **Commande non payée** : la place reste bloquée jusqu'à l'expiration de la session Stripe (30 minutes). Accepté pour la démo.
6. **Flux iCal** : les nuits bloquées par le commerçant sont exportées comme occupées (voir A4).
7. **Heures d'arrivée et de départ des chambres** : modifiables dans Pages CMS (aujourd'hui 16 h et 11 h en dur).
8. **Nombre de personnes** demandé à la réservation de chambre, de 1 à la capacité de la chambre, vérifié côté serveur.
9. **CSP** : l'en-tête n'autorise plus `'unsafe-inline'` ; les empreintes des scripts et styles en ligne sont écrites dans la configuration au build.
10. **Avis** : fictifs dans la démo. Pour un vrai client, le commerçant recopie des avis Google choisis dans Pages CMS, avec la mention « Avis Google » et un lien vers sa fiche. Pas d'API Google (coût, conditions d'utilisation).
11. **Sélecteur de langue** : icône globe + `FR | EN`, langue courante mise en avant, pas de drapeaux.
12. **Allergie, régime ou grossesse** : encadré visible à côté des demandes particulières, « appelez-nous » avec le lien `tel:`. Toujours aucune donnée collectée (données de santé, C11).
13. **Version ordinateur et nouvel espace commerçant** (vue d'ensemble de toutes les réservations, onglets par type) : maquette v2 validée le 9 décembre 2026 (`design/v2/`, avec ses décisions : onglet d'ouverture, périodes Aujourd'hui / 7 jours / 30 jours, « Marquer comme traitée » avec annulation, tuiles de synthèse, heures écrites `14:00`).

## 15. Décisions du 9 décembre 2026 (soir)

Après essai des runs 1 et 2 sur le site de dev. Le travail correspondant est le groupe I de `docs/backlog.md`.

1. **Capacité des tables par service** : `capacite` dans `horaires.json` est le nombre de couverts pour tout le service (midi ou soir), et non plus par créneau d'arrivée de 30 minutes. Le nombre maximal de couverts par réservation (12 aujourd'hui, au-delà : devis) devient modifiable dans Pages CMS.
2. **Espace commerçant** : en français uniquement. Barre propre (« Espace commerçant », « Voir le site », « Se déconnecter ») à la place de l'en-tête du site. Période « Demain » en plus d'Aujourd'hui / 7 jours / 30 jours, pour préparer le lendemain à la fermeture. Étiquettes de type (table, chambre, panier, soirée, devis) de couleurs différentes, avec une icône.
3. **Démo** : la réinitialisation crée aussi un séjour, une place de soirée et un panier confirmés, pour que chaque onglet de l'espace commerçant ait du contenu.
4. **Noël** : le bandeau « Menu de Noël » mène à un menu de Noël (contenu modifiable, sur la page carte), pas seulement à la réservation. La « Soirée contes et cidre » est remplacée par un événement de Noël avec une photo.
5. **Équipe** : portraits générés par IA de personnes fictives (fournis par Valérian), crédités « Image générée par IA, personne fictive ». Pour un vrai client : photos de l'équipe réelle.
6. **Paiements sur le dev** : bac à sable Stripe avec une clé restreinte (Checkout Sessions en écriture) et un webhook sur `checkout.session.completed` et `checkout.session.expired` ; essai réussi le 9 décembre 2026.
7. **C1** accepté : offre Free sans engagement de disponibilité, à écrire dans les conditions proposées aux clients. **C7** : une offre gratuite Brevo par client (300 mails par jour chacune), suffisant pour un commerce.

## 16. Décision du 10 décembre 2026 : modification du contenu dans l'espace commerçant

Le commerçant modifie tout le contenu du site (horaires, fermetures, carte, paniers, événements, chambres, annonces, équipe, crédits, pages légales) dans `/admin`, en français, au lieu de Pages CMS (ADR 0007). Le contenu reste dans Git ; l'API enregistre chaque modification par un commit via une application GitHub, et le site est republié en 2 minutes environ. Avant de publier, le commerçant voit le résumé de ses changements (ancienne → nouvelle valeur). Un seul outil et un seul compte pour le commerçant. C4 devient sans objet. Le travail correspondant est le run 4 de `docs/backlog.md`.
