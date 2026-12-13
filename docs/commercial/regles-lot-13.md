# Lot 13 : écrans du crédit client, des validations et des avis (règles et constats)

Aucune règle métier nouvelle : les écrans appliquent celles de `regles-lot-7.md` et affichent les messages du serveur. Fichiers : `fiches/[id]/credit.tsx`, `fiches/[id]/page.tsx` (une ligne : la section après les conditions), `validations/page.tsx` et `web/src/components/notifications.tsx`.

## Comportements à l'écran

- **Section « Crédit client » de la fiche** (`GET /commercial/credit/fiches/{id}`) : une carte par société visible, avec plafond et code client en vigueur, l'ouverture de compte (trois étapes datées, commentaire ou motif du refus) et les demandes de plafond (montant, garantie, avis du directeur commercial, décision). La section n'apparaît pas si la fiche n'est pas lisible par l'API.
- **Boutons** : seulement selon les `droits` de la réponse (`peutDemanderOuverture`, `peutDemanderPlafond`, `peutTraiter`, `peutDonnerAvis`, `peutDecider`). Un bandeau nomme ce qui manque (registre de commerce, identifiant fiscal) quand la demande d'ouverture est impossible faute d'identité.
- **Demande d'ouverture** : un doublon probable ou un partenaire proche s'affiche par `PanneauDoublons` (lot 11) ; choisir un partenaire ou confirmer rejoue la demande avec `partenaireId` ou `malgreDoublonsProbables`. Si la fiche est réunie à celle du partenaire, l'écran suit la fiche finale.
- **Étapes** : valider ou refuser (motif obligatoire pour refuser), code client à la dernière étape ; avis (favorable, défavorable, refus direct, texte obligatoire) ; décision (accorder avec montant, ou refuser).
- **Pièces** : deux blocs `Documents` (contexte `commercial_fiche`, catégories `ouverture_compte` et `plafond`), avec la catégorie dans la requête pour que le dépôt soit juste pour qui traite une étape.
- **Validations** (`GET /commercial/validations`) : « À traiter par vous » et « Mes demandes en cours ». Les mêmes fenêtres d'action que la fiche servent ici (exportées de `credit.tsx`).
- **Cloche** : lit `/notifications/etapes` et `/notifications/commercial`, fusionnées par date. Un avis commercial ouvert est marqué lu (`POST /notifications/commercial/{id}/lu`) ; une panne d'une source ne masque pas l'autre.

## Constats et besoins

- Aucun fichier gelé modifié. Fichiers hors liste 6.2 : `docs/commercial/regles-lot-13.md` seulement.
- La pastille du menu vient du layout (gelé) : elle lit déjà `/commercial/a-traiter`.
- La liste « à traiter » ne renvoie pas la modalité demandée d'un plafond : la fenêtre de décision part sans elle (le montant demandé préremplit le montant accordé). Sur la fiche, la modalité est préremplie.
- L'écran ne propose pas « Tout marquer comme lu » : l'avis est lu à l'ouverture ; le point d'accès `/notifications/commercial/tout-lu` existe si le coordinateur le veut dans la cloche.
- Les noms des intervenants des étapes ne sont pas fournis (constat du lot 7) : l'écran n'affiche que les dates.
