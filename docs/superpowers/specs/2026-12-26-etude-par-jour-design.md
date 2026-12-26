# Page Étude : affichage par jour et calendrier, comme le Planning ; alertes d'échéance

Demandé par Yassine le 2026-12-26 : « dans la page étude il faut proposer un affichage identique à celui du planning, avec les éléments sans affectation ni date + affichage par jour, et également un affichage calendrier. Une notification d'alerte arrive avant un jour de la date, au jour de la date, et s'il y a des études en retard. Les alertes de retard arrivent aussi chez l'ingénieur en chef et le chef de projet. »
Production (`main`) d'abord. « Choix » : précision ajoutée par Claude, à noter « À confirmer » dans BUSINESS_RULES.

## A. Deux affichages, comme dans le Planning
1. Bascule **Liste / Agenda** : mêmes composants que le Planning (bascule, titres de jour, agenda mois et semaine, couleurs, mots). Mettre en commun ce qui est propre à la page Planning (titre de groupe) plutôt que le recopier. Choix gardé par appareil.
2. **Liste par jour** de livraison. En haut, **« À planifier »** : les projets **sans date**, avec ou sans ingénieur, y compris « Nouvelle date à fixer » ; ceux sans ingénieur d'abord, marqués « À affecter ». Puis un titre par jour (retard, aujourd'hui, demain en toutes lettres) avec le nombre de projets. En bas, **« Chez le client »** : dates suspendues, elles ne se rangent pas à un jour.
3. Un projet daté sans ingénieur reste à son jour, marqué « À affecter ».
4. Chaque projet reste **pliable** pour voir ses dalles, avec ingénieur et date modifiables sur la ligne : rien de la page actuelle ne se perd. Une date saisie déplace le projet à son jour sans perdre le focus ni le défilement.
5. **« À planifier » ne repousse pas les jours** : la production y a environ 130 projets. Le groupe montre les 10 premiers puis « Voir les n autres », se plie, et garde son vrai nombre ; les jours datés sont toujours visibles sur la première page. Même règle pour « Chez le client ».
6. **Agenda** : chaque étude à sa date de livraison (projet, ingénieur, étape ; rouge en retard, orange aujourd'hui et demain), clic vers la fiche au bon onglet. À côté ou dessous comme dans le Planning, les projets sans date. Les dates suspendues chez le client figurent en gris. Téléphone comme le Planning.
7. Filtres, recherche, compteurs et visibilité inchangés, valables dans les deux affichages ; ajouter le filtre par date du Planning (En retard, Aujourd'hui, Cette semaine, Sans date, période).

## B. Alertes d'échéance (cloche et notification du navigateur)
1. **Trois avis distincts**, chacun avec sa notification : **la veille**, **le jour même**, **en retard** à partir du lendemain. Aujourd'hui, le jour même ne renotifie pas : à corriger.
2. **Destinataires** : veille et jour même, l'ingénieur d'étude ; retard, l'ingénieur d'étude **et l'ingénieur en chef et le chef de projet**. Choix : le directeur reçoit aussi les retards. Choix : sans ingénieur affecté, la veille et le jour même vont à ceux qui affectent, sinon personne ne serait prévenu.
3. Choix : un **retard reste dans la cloche tant que l'étude n'est pas terminée** (plus de disparition après sept jours), sans renotifier chaque jour. S'il y en a beaucoup, ils ne chassent pas les autres avis.
4. Jamais d'avis pour un projet bloqué, supprimé, ou dont la date est suspendue. Une seule alerte quand une demande du Planning porte la même échéance ; la personne prévenue par l'une ne doit pas se retrouver sans aucune.
5. Celui qui vient de fixer une date ne reçoit pas l'avis du moment, mais reçoit ensuite les suivants (veille, jour, retard) s'il en est destinataire.
6. Les avis « affectation reçue » et « nouvelle date à fixer » ne changent pas.

## Technique
Tests d'abord : rangement (retard, jour, à planifier, client), pagination des groupes, bornes de l'agenda, chaque avis et chaque destinataire, passage d'un avis à l'autre au jour du Maroc. Pas de migration attendue. Page rapide avec 225 projets. Documentation à jour.
