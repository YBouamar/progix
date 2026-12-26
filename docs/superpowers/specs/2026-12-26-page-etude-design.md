# Page Étude : suivre la phase d'étude des projets, et une seule affectation de l'ingénieur d'étude

Demandé par Yassine le 2026-12-26 : « la page étude est hors contexte ; elle doit suivre l'avancement de la partie étude du projet, qui commence par le devis, puis pré-exécution, jusqu'à valider les fichiers de la dalle ». Ses réponses du même jour : **un seul ingénieur d'étude par projet** ; l'**ingénieur en chef affecte aussi** ; **une date de livraison, suspendue tant que le devis attend le client**, nouvelle date demandée à l'acceptation ; pièces de l'étude et générateur de fond de plan : « je ne veux rien garder, les fichiers d'étude sont ajoutés dans les fichiers de dalle par l'ingénieur et le technicien (dessinateur) peut les consulter pour commencer la préparation des plans d'exécution ».
Production (`main`) d'abord. « Choix » : précision ajoutée par Claude, à noter « À confirmer » dans BUSINESS_RULES.

## A. L'affectation, une seule source : le projet
1. Le projet porte son **ingénieur d'étude** (un seul, historique gardé) et la **date de livraison de l'étude**. Affectent et datent : directeur, chef de projet, ingénieur en chef. Affectables : ingénieur, ingénieur en chef. Un compte désactivé reste affiché, sans être proposé. Affecter, remplacer et retirer sont possibles, tracés.
2. **Même composant partout** pour l'ingénieur d'étude (avec sa date) et l'ingénieur d'exécution : même présentation, mêmes libellés, mêmes gestes. Il se trouve dans la page Étude (sur la ligne), la fiche projet (onglet Informations, onglet Devis et contrats et Pré-exécution pour l'étude, onglet Exécution pour l'exécution), l'onglet Équipe et partenaires (les deux). Jamais deux façons de faire la même chose. Les droits d'affecter l'ingénieur d'exécution ne changent pas.
3. **Devis** : l'ingénieur du devis est l'ingénieur d'étude du projet. Plus de choix séparé dans la fiche ni dans l'éditeur. Changer l'ingénieur d'étude met à jour les devis en brouillon ; un devis envoyé, validé, remplacé ou annulé garde le sien. Changer l'ingénieur ne remet pas la relecture à faire (règle existante). Choix : un ingénieur qui crée le premier devis d'un projet sans ingénieur d'étude le devient ; s'il y en a un, il le reste.
4. **Planning** : à la transformation d'une demande en projet, le premier ingénieur encore actif devient ingénieur d'étude, et la date limite la date de livraison. Choix : tant que la demande liée est ouverte, changer l'ingénieur ou la date d'un côté vaut de l'autre ; jamais deux alertes pour la même échéance.
5. **Listes** : liste des projets, liste des devis (filtre), « Répartition des ingénieurs » distinguent Étude et Exécution. La répartition permet de basculer entre les deux ; en Étude, déposer une carte affecte l'ingénieur d'étude.
6. **Reprise** (migration, sans avis) : ingénieur d'étude = celui qui porte le plus de dalles dans les affectations d'étude actives ; à défaut celui du devis non annulé le plus récent ; à défaut aucun. Aucune date inventée. Les anciennes affectations par dalle restent en base, pour l'historique, sans plus servir.

## B. L'avancement d'une dalle dans l'étude (calculé, jamais saisi)
1. **Devis à faire** : dalle dans aucun devis en cours ou validé. 2. **Devis en cours** : brouillon. 3. **Chez le client** : devis envoyé. 4. **Pré-exécution** : devis validé, chiffrage ou exports à faire ; signale « Dépassement à valider » (sans montant). 5. **Fichiers à valider**. 6. **Terminée** : fichiers de la dalle validés (ou repris), ou dalle déjà engagée dans l'exécution.
2. Barre de quatre crans : devis fait, devis accepté, pré-exécution, fichiers validés, plus l'état en toutes lettres (jamais la couleur seule).
3. Un projet est **en étude** tant qu'une dalle n'est pas terminée. Un projet sans dalle y figure (« Dalles à saisir »). Supprimé ou terminé : absent. Bloqué : présent, marqué. Son étape affichée est la moins avancée de ses dalles non terminées.
4. « Déclarer l'étude terminée » et « Rouvrir » disparaissent : la validation des fichiers fait foi.

## C. La date
1. Retard : date passée et étude non terminée ; orange aujourd'hui et demain (règle du Planning, `HeureMaroc`).
2. **Suspendue** quand toutes les dalles non terminées attendent le client : « En attente du client », jamais en retard.
3. À l'acceptation du devis, une date fixée pour le devis ne vaut plus : « Nouvelle date à fixer », avis à ceux qui affectent. Une date fixée pendant l'attente vaut pour la suite. Idée : la date retient l'étape pour laquelle elle a été fixée, sans événement entre modules.
4. Cloche : affectation reçue (ingénieur), échéance proche ou dépassée (ingénieur, et ceux qui affectent), nouvelle date à fixer (ceux qui affectent), sept jours, jamais pour sa propre action.

## D. La page Étude
1. **Regroupée par projet**, pliée par défaut ; un clic sur le chevron déplie les dalles ; « Tout plier / Tout déplier » ; choix gardé par appareil. Choix : pour un ingénieur, ses projets en retard ou du jour arrivent dépliés.
2. Ligne du projet : libellé, référence, client, nombre de dalles et terminées, étape, ingénieur d'étude, date ; ces deux derniers modifiables **sur la ligne** pour qui affecte (comme la date du Planning : enregistrée à la validation du champ, conflit visible, défilement gardé). Ligne d'une dalle : `NomDalle` (niveau en évidence), surface, barre, état.
3. **Clic** sur le projet : sa fiche. Clic sur une dalle : la fiche, à l'onglet de son étape (Devis et contrats, Pré-exécution), sur la dalle quand l'onglet le permet. **Plus aucune fenêtre d'étude.**
4. **Qui voit quoi** : l'ingénieur, les seuls projets dont il est l'ingénieur d'étude (contrôlé par l'API, compteur du menu compris) ; ingénieur en chef, chef de projet, directeur, tout.
5. Filtres avec leur nombre : Tous, À affecter, En retard, Sans date, puis par étape ; recherche ; ingénieur (pour qui voit tout). Tri : en retard, puis par date, puis sans date. Pagination par projet ; production : environ 180 projets, la page doit rester rapide (pas une requête par projet).
6. Téléphone : cartes lisibles à 390 px, cibles de 44 px.
7. Aucun montant dans cette page.

## E. Ce qui disparaît
1. La fenêtre d'étude, les pièces de l'étude, le générateur de fond de plan (écran, API, bibliothèques et services qui ne servent qu'à lui, à vérifier avant de retirer).
2. **Les fichiers déjà déposés comme pièces ne sont pas effacés** (choix) : 11 en production, ils passent dans les « Fichiers de la dalle », lisibles par le dessinateur dans Exécution. Leur nom garde leur nature si elle n'y est pas (« Plan de coffrage - ... »). La reprise ne prévient personne et ne change pas la validation des fichiers.
3. Les liens, avis, compteurs, tableaux de bord et la performance des ingénieurs qui lisaient les études par dalle lisent la nouvelle source. Les anciennes adresses mènent à la page Étude.
4. Le dessinateur consulte les fichiers de la dalle dans l'onglet Exécution (déjà en place) : le vérifier.

## Technique
- Le module Projets porte l'affectation et la date ; l'état des devis et de la pré-exécution vient d'une interface de `Contracts.cs`, en lot.
- Migrations nouvelles seulement, rejouées sur une base remplie comme la production. Rôles par `Policies`. Tests d'abord : règles d'étape, de date et de reprise ; intégration : visibilité, droits, synchronisation devis et planning, fichiers repris.
- `scripts/donnees-demo.py` au bout, avec des projets à chaque étape. BUSINESS_RULES, DECISIONS, PROGRESS à jour, règles remplacées signalées.
