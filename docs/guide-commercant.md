# Guide du commerçant

Une page pour modifier votre site sans développeur. Le site se met à jour tout seul environ 2 minutes après chaque publication.

## Se connecter

Ouvrez l'espace commerçant du site (`/admin`) et connectez-vous avec votre compte Microsoft ou GitHub. Le contenu se modifie dans l'onglet **Contenu**.

## Modifier le site

L'onglet **Contenu** ouvre trois raccourcis (**Horaires et fermetures**, **Annonces (bandeau de l'accueil)**, **Agenda des soirées**) et, dessous, **Tout le contenu** : la carte, les chambres, les paniers, les photos, les textes de l'accueil, les pages légales.

1. Ouvrez la fiche, changez ce qu'il faut. Les champs « (anglais) » sont la version anglaise du site : remplissez-les aussi.
2. **Publier** : le site vous montre la liste de vos changements (« Mardi · soir · Ouverture : 19:00 → 19:30 »). Vérifiez-la, puis **Publier** à nouveau (ou **Annuler** pour revenir à la fiche).
3. Le message « Publication en cours (environ 2 min) » s'affiche, puis « En ligne depuis 14:07 » : le site public est à jour. Si le message dit « La publication a échoué : rien n'a changé sur le site », appelez Valérian.

Bon à savoir :

- Un champ mal rempli est signalé en rouge avant la publication, avec la raison (« Champ obligatoire », « Heure au format 19:30 »). Rien n'est publié tant qu'il en reste un.
- Si vous quittez une fiche sans publier, le site vous demande d'abord si vous abandonnez vos modifications.
- « Modifié entre-temps » : quelqu'un d'autre (ou vous, sur un autre appareil) a publié cette fiche pendant que vous la modifiiez. **Recharger** affiche la version en ligne ; refaites ensuite votre changement.
- **Ajouter une annonce**, **Ajouter une soirée**… en bas d'une liste crée une nouvelle fiche ; **Supprimer** (en bas d'une fiche) la retire du site après confirmation.

## La carte

1. **Contenu** → **Tout le contenu** → **La carte**.
2. Trouvez le plat dans sa catégorie, changez le prix (en euros, « 11,50 ») ou le texte. **Ajouter** sous la liste crée un plat ; les flèches le montent ou le descendent ; la croix le retire.
3. Touchez les allergènes présents dans le plat (liste officielle des 14).
4. **Publier**.

Pour mettre un plat en avant comme menu du jour, choisissez **Oui** à **Menu du jour**.

## Heures d'arrivée et de départ des chambres

Dans **Horaires et fermetures**, le bloc **Arrivée et départ des chambres** donne l'heure à partir de laquelle on arrive (16:00) et l'heure avant laquelle on part (11:00). Elles valent pour toutes les chambres et s'affichent sur la page de chaque chambre et dans l'e-mail de confirmation.

## Couverts et taille des tables

Dans **Horaires et fermetures**, chaque service (midi, soir) a un nombre de **couverts pour tout le service** : c'est le nombre de personnes que vous pouvez servir sur tout le midi ou tout le soir, tous créneaux d'arrivée confondus. Avec 24 couverts, une table de 6 à 19:00 laisse 18 places pour le reste de la soirée, quel que soit le créneau choisi.

**Personnes au maximum par réservation de table** (12 au départ) : au-delà, le site propose une demande de devis au lieu de la réservation en ligne.

## Horaires de la semaine

**Contenu** → **Horaires et fermetures**. Chaque jour a trois boutons : **Midi**, **Soir**, **Fermé**. Touchez **Midi** ou **Soir** pour ouvrir ou fermer ce service ; un jour sans service est un jour de fermeture. Sous chaque service ouvert : l'heure d'ouverture, la dernière réservation possible, la fermeture, les couverts et l'écart entre deux créneaux. Puis **Publier**.

## Fermer une date

1. **Contenu** → **Horaires et fermetures**.
2. Plus bas, **Fermetures exceptionnelles** → **Ajouter** : la date et le motif (« congés », « mariage privé »…).
3. **Publier**. Ce jour-là, le site affiche « Fermé aujourd'hui », la réservation de table et le retrait des paniers ne proposent plus de créneau.

Les dates de chambre se bloquent dans l'espace commerçant du site (`/admin`), pas ici : c'est immédiat.

## Chambres : bloquer des dates et relier Booking ou Airbnb

- Espace commerçant (`/admin`) → onglet **Chambres** → **Bloquer des dates** : la chambre, la première nuit et le jour de reprise. Les nuits bloquées ne sont plus proposées sur le site. **Débloquer** les remet en vente.
- **Copier le lien iCal** donne l'adresse du calendrier de la chambre. Collez-la dans Booking, Airbnb ou Google Agenda (« importer un calendrier ») : les nuits réservées sur votre site et les dates bloquées y apparaissent comme indisponibles, sans nom de client. Ne partagez ce lien qu'avec ces plateformes.
- Le client paie 30 % d'acompte en ligne et le solde sur place. S'il annule 7 jours ou plus avant l'arrivée, remboursez l'acompte depuis votre tableau de bord Stripe (pas automatique).

## Paniers à emporter

- Les produits, prix et options se modifient dans **Paniers à emporter**. Le champ « Commander au moins … heures avant le retrait » fixe la date limite de commande.
- Options : donnez un nom au choix (« Garniture », « Taille ») puis une ligne par option, avec son supplément éventuel. Le client en choisit une. Une option en rupture : cochez **Épuisé pour le moment**, elle reste visible mais barrée et ne peut plus être commandée.
- Les jours et heures de retrait, et le nombre de commandes par créneau, se règlent dans **Horaires et fermetures** → **Retrait des paniers à emporter**.
- Une commande n'arrive chez vous qu'une fois payée : vous recevez l'e-mail « Panier payé à préparer » et elle apparaît dans l'espace commerçant, le jour du retrait.
- Le paiement passe par Stripe : l'argent arrive sur votre compte Stripe. Dès que vous encaissez en ligne, des conditions générales de vente (CGV) sont obligatoires sur le site.

## Bandeau d'annonce et soirées

- **Contenu** → **Annonces (bandeau de l'accueil)** → **Ajouter une annonce** : un titre (en gras), un texte court, un lien facultatif (une page du site comme `/carte`, ou une adresse `https://…`) et deux dates. Le bandeau s'affiche du premier jour au dernier inclus, puis disparaît tout seul. S'il y a plusieurs annonces en même temps, seule celle qui commence le plus tôt s'affiche.
- **Contenu** → **Agenda des soirées** → **Ajouter une soirée** (ou touchez une soirée pour la modifier) : nom, date, heure, nombre de places, prix par personne (0 = gratuit). Une soirée passée disparaît du site toute seule ; **Supprimer** la retire tout de suite.
- **Affiche ou photo** : facultatif. Si vous ajoutez une image, décrivez-la en français et en anglais (pour les personnes malvoyantes). La prochaine soirée apparaît aussi sur l'accueil.

## Photos et crédits

- **Changer la photo** (ou **Ajouter une photo**) sous une image : choisissez une photo du téléphone ou de l'ordinateur (JPEG, PNG ou WebP). Le site la réduit avant de l'envoyer, puis l'affiche dans la fiche ; elle part en ligne avec la prochaine publication. **Retirer la photo** n'existe que là où la photo est facultative.
- Les photos de démonstration viennent de Wikimedia Commons, sous licence libre (domaine public, CC0, CC BY ou CC BY-SA). Ces licences demandent de citer l'auteur : chaque photo est listée dans **Crédits photos**, affichés en bas des mentions légales.
- Quand vous remplacez une photo par la vôtre, retirez sa ligne de **Crédits photos**. Une photo prise par vous ou pour vous n'a pas besoin d'y figurer. Si vous reprenez une photo d'un autre site, vérifiez sa licence et ajoutez-la avec son auteur, sa licence et l'adresse de sa page.
- Décrivez toujours la photo en français et en anglais (pour les personnes malvoyantes).

## Avis clients

Le site n'affiche que les avis que vous choisissez, recopiés à la main (aucune connexion à Google) :

1. Ouvrez votre page Google, choisissez deux ou trois avis récents.
2. **Avis mis en avant** → ajoutez l'avis : auteur (prénom, ou prénom et initiale), note, texte, traduction anglaise, source **Avis Google**. Recopiez le texte sans le modifier.
3. Dans **Informations de l'établissement**, collez le lien de votre page d'avis Google : le site affiche « Tous nos avis sur Google » sous les avis.

## Pages légales

- **Pages légales** contient les mentions légales, la politique de confidentialité et les conditions de vente. Remplacez chaque `[à compléter]` (SIRET, directeur de la publication, médiateur de la consommation) avant la mise en ligne, et faites relire les textes : ce sont des modèles.
- Changez la date « Mise à jour » quand vous modifiez un texte.

## Accepter une réservation

Dans l'espace commerçant du site (`/admin`), connectez-vous avec votre compte Microsoft ou GitHub. La page **Réservations et commandes** montre toutes les demandes : tables, arrivées en chambre, paniers, soirées et devis.

- Les onglets trient par type, avec leur nombre : **À traiter**, **Tout**, **Tables**, **Chambres**, **Paniers**, **Soirées**, **Devis**. Sur téléphone la page s'ouvre sur **À traiter**, sur ordinateur sur **Tout**.
- Les boutons **Aujourd'hui**, **Demain**, **7 jours** et **30 jours** choisissent la période (les devis s'affichent toujours). **Demain** sert à préparer le lendemain à la fermeture.
- Sur ordinateur, quatre cases résument la journée (ou le lendemain avec **Demain**) : couverts du midi et du soir, arrivées en chambre, paniers à préparer pour le prochain jour de retrait.
- Chaque demande porte une étiquette de couleur avec une icône selon son type : table (bleu), chambre (violet), panier (vert), soirée (ambre), devis (rose).
- En haut, **Voir le site** ouvre l'accueil et **Se déconnecter** ferme votre session.

Chaque demande de table ou de soirée gratuite a deux boutons, **Accepter** et **Refuser**, puis une confirmation. Le client reçoit un e-mail automatiquement. Les paniers et les places de soirée payantes sont confirmés par le paiement : rien à accepter.

## Demandes de devis

Les demandes de devis pour un groupe (formulaire de la page Contact) arrivent par e-mail et dans l'espace commerçant, onglet **Devis**. Répondez au client par e-mail (répondre à l'e-mail suffit) ou par téléphone, puis touchez **Marquer comme traitée**. Une erreur ? **Remettre à traiter** la fait revenir. Le message du client est effacé le lendemain de la date demandée (données personnelles) ; la demande disparaît 90 jours après.

## Ajouter l'espace commerçant à l'écran d'accueil

Pour ouvrir l'espace commerçant d'un geste, comme une application :

- **iPhone (Safari)** : ouvrez `/admin` et connectez-vous, touchez le bouton Partager (le carré avec une flèche vers le haut), puis **Sur l'écran d'accueil**, et **Ajouter**. L'icône « Espace commerçant » apparaît sur l'écran d'accueil.
- **Android (Chrome)** : ouvrez `/admin` et connectez-vous, touchez le menu ⋮ en haut à droite, puis **Ajouter à l'écran d'accueil** (ou **Installer l'application**), et confirmez.

Si la connexion a expiré, l'icône vous ramène à la page de connexion, puis à vos demandes.

## En cas de souci

Le site refuse de publier ? Le champ en rouge dit pourquoi (champ obligatoire vide, heure au format 19:30, prix en chiffres). « GitHub ne répond pas » : réessayez dans un instant, rien n'a été modifié. Sinon, appelez Valérian.
