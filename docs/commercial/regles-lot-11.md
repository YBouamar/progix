# Lot 11 : écrans des prospects, du portefeuille et des fiches (règles et constats)

Écrans sous `web/src/app/(app)/commercial/` : `prospects/` (`page.tsx`, `prospect-sheet.tsx`, `import.tsx`, `types.ts`), `clients/` (`page.tsx`, `prescripteurs.tsx`) et `fiches/[id]/` (`page.tsx`, `identite.tsx`, `conditions.tsx`, `chronologie.tsx`, `affaires.tsx`). Aucune règle métier nouvelle : les écrans appliquent celles de `regles-lot-5.md` et affichent les messages du serveur.

## Comportements à l'écran

- **Liste des prospects** : compteurs du serveur (actifs, nouveaux du mois, devenus clients de l'année avec leur part, à qualifier), pastilles par source, filtres statut, commercial (direction : « À affecter » compris) et archivés, recherche différée, pages de 100, export Excel avec les mêmes filtres. Boutons selon `droits` de la réponse. Téléphone par `AffichageCoordonnee`. Téléphone masqué : mention en pied de tableau. Téléphone : cartes sur téléphone (`tableau-cartes`).
- **Création** : panneau latéral. Un 409 affiche le doublon au lieu de créer : lien vers la fiche existante, ou partenaires proches avec « Ouvrir sa fiche » (`POST /fiches/partenaire/{id}`). « Créer quand même » n'apparaît que si le serveur dit `confirmable` (même téléphone seulement). ICE, CIN ou nom identique : aucun contournement.
- **Import** : aperçu dès le choix du fichier (rien n'est écrit), relu si la source, la société ou le commercial changent ; confirmation envoie `confirmer=true`. Statuts de ligne : à créer, créé, déjà présent, déjà dans PROGIX, erreur. Trame par `GET /prospects/import/trame.xlsx`.
- **Fiche** : qualification (4 statuts, prospect seulement), identité et coordonnées (modification, complétion d'une coordonnée vide), conditions par société (région et assurance crédit réservées à la direction ; plafond et code client en lecture seule, ils viennent des circuits du lot 7), affectation du commercial avec date d'effet et historique, affaires, comptes rendus et chronologie, rattachement (partenaire choisi, ou créé depuis la fiche, doublons proposés, réunion de fiches suivie d'une redirection) et archivage.
- **Masquage** : une coordonnée masquée n'est jamais envoyée dans la modification (le serveur garde la valeur) ; son champ affiche « Masqué ».
- **Portefeuille** : direction, tous les clients de PROGIX ; technico-commercial, les siens. Un client sans fiche ouvre la sienne par `POST /fiches/partenaire/{id}`. Filtre par commercial (équipe des paramètres) pour qui a `com_portefeuille`. Onglet Prescripteurs (liste, filtre de type, création avec doublons) pour qui a `com_tiers`, `com_affaires` ou `com_prospects`.
- Sociétés proposées : celle du compte s'il est limité (`user.entite`), les deux sinon.

## Constats et besoins

- Aucun fichier gelé modifié. Fichiers ajoutés hors de la liste de la section 6.2 (noms propres au lot) : `prospects/types.ts` et `clients/prescripteurs.tsx` (le texte du lot confie les prescripteurs à `clients/page.tsx`).
- `PartenaireCombo` (rattachement à un partenaire existant) lit `/partenaires`, qui exige le droit des clients et partenaires : sans lui, le choix reste vide et seul « Créer le partenaire depuis la fiche » est possible. Une recherche en lecture seule des partenaires pour le commercial est un besoin éventuel du lot 1 (contrat), non traité ici.
- Le type du partenaire à la création du rattachement n'est pas choisi à l'écran : le serveur applique « client final » par défaut.
- Les libellés des types de partenaire sont écrits en dur dans `identite.tsx`, `clients/page.tsx` et `prescripteurs.tsx` (le serveur n'en renvoie pas sur ces points d'accès).
- Le lot 13 ajoute sa section crédit dans `fiches/[id]/page.tsx` (colonne de cartes ordonnée, ajout d'une ligne).
