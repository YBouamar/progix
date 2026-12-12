# Lot 5 : services (renforcement, réparation, inspection)

Rédigé le 2026-12-12, d'après les réponses de Yassine du même jour. Prolonge le lot 4 (`docs/PROPOSITION_ACTIVITES.md`).

## 1. Décisions du 2026-12-12

| Question | Décision |
|---|---|
| Modèle | Les services sont des **activités du lot 4** : étapes réglables, suivi par zone, devis à prix libre, contrat et facture comme les autres. |
| Chiffrage d'une ligne de devis | Au forfait, au métré (m²) ou dans une autre unité (mètre linéaire, unité, heure...), choisie par ligne. |
| Qui intervient | Une **équipe dédiée** (ingénieurs et **techniciens**, nouvelle fonction), affectée à l'équipe du projet ; et des **partenaires** (BBR, Aquila) désignés sur le projet. |
| Documents de clôture | Rapport d'inspection, procès-verbal de fin de travaux, et document exigé réglable par étape. |
| Facturation | Un **bon d'intervention** signé remplace le bon de livraison pour les zones terminées ; la facture se fait depuis ce bon, comme aujourd'hui. |
| Partenaires | Désignés sur le projet (fiche partenaire), pour information et documents ; pas d'accès à PROGIX. |
| Planning | **Date d'intervention prévue** sur chaque zone, visible dans la liste des interventions. |

## 2. Conception

- **Activité de service** : une activité porte la case « Prestation de service ». Trois activités de départ : renforcement, réparation, inspection. Étapes de départ (hypothèse, réglables) :
  - renforcement et réparation : diagnostic ; étude ; intervention ; procès-verbal de fin de travaux (document exigé) ; bon d'intervention ;
  - inspection : visite ; rapport d'inspection (document exigé) ; bon d'intervention.
- **Bon d'intervention** : l'étape de nature « livraison » d'une activité de service s'appelle « Bon d'intervention ». La zone s'y met quand c'est son étape courante (toutes les étapes avant sont faites), sans mouvement de stock. Même circuit que le bon de livraison (signature, facture), titre et numérotation propres (BI).
- **Technicien** : nouvelle fonction d'origine, limitée à ses affectations comme l'ingénieur. Les ingénieurs et techniciens s'affectent à l'équipe du projet (plusieurs techniciens). [décidé 2026-12-12] L'ingénieur en charge du projet pilote l'opération et réalise toutes les étapes, sans répartition par fonction ; le bon d'intervention est émis par le responsable administratif, l'ingénieur en charge, le chef de projet ou le directeur.
- **Partenaire intervenant** : nouveau type de partenaire « Sous-traitant » et rôle du projet « Sous-traitant (intervention) ».
- **Date prévue** : sur chaque zone d'un projet de service ; page « Interventions » (zones des projets de service, triées par date prévue ; le technicien et l'ingénieur ne voient que leurs projets).
- **Devis par unité** : chaque ligne d'un devis à prix libre porte une unité (m², forfait, ml, u, h) et une quantité ; montant = quantité × prix unitaire. Le m² reste l'unité par défaut, avec la surface de la zone.

## 3. Étapes, chacune testée avant la suivante

1. **Activités de service, technicien, équipe, partenaire, date prévue** (codée le 2026-12-12) : case « Prestation de service », activités de départ, fonction Technicien, affectation des techniciens, contrôle de l'affectation, type et rôle « Sous-traitant », date prévue, page « Interventions ».
2. **Devis par unité** (codée le 2026-12-12) : unité et quantité par ligne de devis à prix libre, document du devis et facture.
3. **Bon d'intervention** (codée le 2026-12-12) : bon des zones terminées des activités de service, PDF, signature, facture depuis le bon.
