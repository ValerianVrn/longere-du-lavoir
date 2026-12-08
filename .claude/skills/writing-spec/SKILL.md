---
name: writing-spec
description: Transforme intent.md en spec.md (exigences et conception) en une seule session. À utiliser au début d'une nouvelle fonctionnalité ou d'une nouvelle étape, ou quand intent.md change.
---

# Rédiger spec.md à partir d'intent.md

Le spec est le contrat entre l'intention et le code. Il doit permettre de coder sans reposer de question.

## Workflow

Copie cette checklist et coche au fur et à mesure :

```
- [ ] 1. Lire intent.md en entier, puis le spec.md existant s'il y en a un
- [ ] 2. Lister les questions ouvertes et les poser AVANT d'écrire
- [ ] 3. Écrire spec.md avec le gabarit ci-dessous
- [ ] 4. Relire : chaque exigence est testable, chaque contrainte d'intent.md est couverte
- [ ] 5. Faire valider par Valérian avant tout code
```

## Gabarit

```markdown
# Spec : <fonctionnalité ou étape>

## Périmètre
Ce qui est inclus. Ce qui est explicitement exclu (reprendre « Hors périmètre » d'intent.md).

## Exigences
| Id | En tant que | Je veux | Critère d'acceptation (vérifiable) |
| --- | --- | --- | --- |
| R1 | client | réserver une table | la réservation apparaît « demandée » dans /admin et un mail part |

## Modèle de données
Documents Cosmos (avec `tenantId`), fichiers de contenu (`web/src/content/...`), champs et types.

## API
| Méthode | Route | Entrée | Sortie | Erreurs | Rôle |

## Écrans
Liste des pages et états (vide, erreur, succès), mobile d'abord.

## Règles métier
Créneaux, capacité, calculs, statuts et transitions.

## Sécurité et RGPD
Données collectées, durée de conservation, routes protégées, secrets.

## Plan de test
Tests unitaires par règle métier, scénario manuel de bout en bout.

## Questions ouvertes
```

## Règles

- Une exigence sans critère d'acceptation vérifiable n'est pas une exigence : la réécrire.
- Ne rien ajouter qui coûte de l'argent à l'hébergement (voir intent.md, « 0 € par client »).
- Si le spec contredit intent.md, le signaler au lieu de trancher.
- Garder le spec court : une étape = un spec de 1 à 3 pages.
