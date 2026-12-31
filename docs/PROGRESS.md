# Avancement de PROGIX

**Dernière mise à jour** : 2026-12-27 (câbles inclinés dans la commande usine) ; 2026-12-26 (page Étude par projet, puis par jour et en agenda, alertes d'échéance) ; 2026-12-25 (dépassement du devis en pré-exécution) ; 2026-12-24 (messagerie, retours planning et circuit d'exécution, mes tâches) ; 2026-12-23 (planning des demandes, informations client) ; 2026-11-24 (négoce retiré de main, conservé sur la branche `negoce`)

**Négoce** (ventes directes, achats et stock) : retiré de `main` le 2026-11-24 pour la recette du post-tension, intégralement conservé sur la branche `negoce` (voir DECISIONS.md).

Remplace `docs/AVANCEMENT.md` et `TODO.md` (2026-10-06), gardés comme historique.



## Ingénieur créateur affecté à l'étude (2026-12-31, branche `prod-bct`)

- Fait : affectation automatique à la création d'un projet, test dans `PerimetreIngenieurTests`. Aucune migration. À reporter sur `refonte-interface`.

## Trame Excel des poutres (2026-12-31, branche `prod-bct`)

- [décidé 2026-12-31, Yassine ; code] Fait : trame téléchargée et réimportée, devis et pré-exécution (`TramePoutres.cs`, `import-poutres.tsx`), fichier d'origine du client lu. Sans migration ni nouvelle route. Test : `PoutresTests`. Points à confirmer : BUSINESS_RULES.md, section 8, « Poutres ».
- À reporter sur `refonte-interface`.

## Prix des poutres : devis, pré-exécution, livraison, facture (2026-12-31, branche `prod-bct`)

- [décidé 2026-12-31, Yassine ; code] Fait : grille des poutres (devis et pré-exécution), lecture d'un PTTotal par poutre, coefficient au Paramétrage, contrôles avant envoi, PDF du devis, du bon et de la facture à la quantité 1. Migrations `Poutres` (Devis et Facturation). Tests : `PoutresTests` (unitaires et intégration). Points à confirmer : BUSINESS_RULES.md, section 8, « Poutres ».
- Reste : la lecture du fichier ADM (étude à part) ; l'onglet Dalles d'un projet Poutre montre toujours la surface.
- À reporter sur `refonte-interface`.

## Type d'ouvrage : Post-Tension ou Poutre Post-Tension (2026-12-31, branche `prod-bct`)

- [décidé 2026-12-31, Yassine ; code] Fait : choix à la création et à la modification (Planning compris), repère « Poutre », filtre de la liste, suivi à l'extraction, type figé dès qu'un prix est calculé. Migration `TypeOuvrage` (Projets). Test : `TypeOuvrageTests`. Point à confirmer : BUSINESS_RULES.md, section 4.
- À reporter sur `refonte-interface`.

## Périmètre de l'ingénieur (2026-12-31, branche `prod-bct`)

- [décidé 2026-12-31, Yassine ; code] Fait : liste des projets filtrée, fiche et devis d'un autre ingénieur en lecture seule, écritures refusées par un contrôle unique, projets sans ingénieur réservés. Migration `CreateurDuProjet`. Tests : `PerimetreIngenieurTests` (unitaires et intégration). Points à confirmer : BUSINESS_RULES.md, à côté de la liste du dessinateur en chef.
- **Toute nouvelle route d'écriture** s'inscrit dans `RoutesEcriture` (`Progix.SharedKernel/PerimetreIngenieur.cs`), sinon un test échoue.
- Reste : les menus Exécution et Chantier et la page Étude peuvent encore montrer des actions sur un projet d'un autre ; l'API les refuse avec le message.
- À reporter sur `refonte-interface`.

## Planning : étiquettes de couleur (2026-12-31, branche `prod-bct`)

- [décidé 2026-12-31, Yassine ; code] Fait : étiquettes (quatre d'office, palette fixe), fenêtre « Étiquettes », pose depuis la fiche, rectangles dans la liste et les cartes, repères dans l'agenda, filtre. Réservé à l'ingénieur en chef, au chef de projet et au directeur. Migration `EtiquettesPlanning`. Test : `EtiquettesPlanningTests`. Points à confirmer : BUSINESS_RULES.md, section du planning.
- À reporter sur `refonte-interface`.

## Compte dessinateur créé par le dessinateur en chef (2026-12-31, branche `prod-bct`)

- [décidé 2026-12-31, Yassine ; code] Fait : `POST /api/personnel` accepte un mot de passe pour un dessinateur, bouton « Nouveau dessinateur » (Exécution, équipe, choix d'un dessinateur). Sans migration. Test : `CompteDessinateurTests`. Points à confirmer : BUSINESS_RULES.md, section de l'exécution.
- À reporter sur `refonte-interface`.

## Planning : la liste s'ouvre sur aujourd'hui (2026-12-31, branche `prod-bct`)

- Fait : défilement jusqu'au premier jour à partir d'aujourd'hui, `page=0` sur `GET /api/planning` (page de ce jour), bouton « Jours précédents ». Sans migration. Test : `PlanningTests`. Règle : BUSINESS_RULES.md, section du planning.
- À reporter sur `refonte-interface`.

## Approbation du dessinateur en chef et rapport BCT (2026-12-31, branche `prod-bct`)

- Fait : approbation des plans avant l'ingénieur (`POST /plans/approuver`, renvoi avec motif, plusieurs dalles, avis dans la cloche), rapport obligatoire pour forcer l'étape 2, migration `ApprobationDessinateurChef`. Tests : `SituationPlansTests`, `CircuitPlansBctTests`, `CircuitBctTests`, `DessinateurChefTests`. Points à confirmer : BUSINESS_RULES.md, section du suivi.
- À reporter sur `refonte-interface`.

## Planning : validation des demandes (2026-12-30, branche `prod-bct`)

- Fait : état Validée, routes `valider` et `annuler-validation`, filtre et compteur « À valider », date prévue dans les informations du projet, migration `ValidationDemandePlanning`. Tests : `DemandePlanningTests`, `PlanningTests`.
## Commercial : ingénieurs et direction (2026-12-29, branche `prod-bct`)

- Fait : ingénieurs, ingénieur en chef, chef de projet et directeur proposés comme commercial (fiche du projet, Planning), groupés après les agents. Test : `CommerciauxProposesTests`. Règle : BUSINESS_RULES.md, section 4.
- Données de production du 2026-12-29 : 94 projets et 52 clients créés depuis la liste validée, cinq fiches en double retirées. Le planning de janvier 2027 est repris une seule fois par script, sans bouton d'import (choix de Yassine).
## Suppression logique d'un client ou partenaire (2026-12-29, déployé en production le 2026-12-29)

- Fait : corbeille sur chaque ligne de Clients et partenaires, motif, case « Fiches supprimées », restauration ; règles dans BUSINESS_RULES.md, tests `ClientSuppressionTests`.
- Migration : `SuppressionClient` (Partenaires), quatre colonnes ajoutées, aucune donnée modifiée.
- Confirmé par Yassine le 2026-12-29 : refus tant qu'un projet actif utilise la fiche, motif obligatoire, projet non restaurable sans ses fiches.
- À reporter sur `refonte-interface`.

## Filtres de la liste des projets (2026-12-28, déployé en production le 2026-12-28)

- Fait : bouton « Filtres » de la page Projets (équipe, intervenants, type, dates), filtres cumulables, rappelés sous la recherche et gardés dans l'adresse. Aucune migration. Règle dans BUSINESS_RULES.md.
- Vérifié : tests d'intégration `FiltresProjetsTests`, écran essayé sur ordinateur et téléphone avec les données de démonstration.
- À reporter sur `refonte-interface`.

## Impressions : nouvelle charte et couleur de chaque société (2026-12-27, déployé en production le 2026-12-27)

- Fait : charte des PDF de la refonte reportée sur `main` (facture, acompte, avoir, devis et conditions, bon de livraison, reçus, contrat, courriers, fiches de chantier, journal de trésorerie), police IBM Plex, couleur de la société choisie dans sa fiche. Contenu des documents inchangé.
- Migration : `ThemeEntite` (Facturation), une colonne, Océan pour APT et Graphite pour BBR.
- Non repris de la refonte : liseré des listes de projets, en-tête coloré de la fiche projet, ordres de fabrication imprimables.
- À l'arrivée sur `refonte-interface` : ne pas reprendre cette migration, la refonte a déjà la colonne.

## Orientation INC des câbles inclinés (2026-12-27, déployé en production le 2026-12-27)

- Fait : troisième orientation INC, en plus de X et Y (commande, vue logistique, import de fichier, lecture des plans, case facultative dans le dossier de plans). Règle : BUSINESS_RULES.md, « Câbles inclinés ». Aucune migration.
- Vérifié : 728 tests unitaires et 143 tests d'intégration passés ; types, lint et build web ; parcours dans Chromium avec un plan incliné réel.
- Mise en service : les 5 câbles ajoutés le 2026-12-27 à une commande sont passés de X à INC (écriture directe en base à la demande de Yassine, tracée dans l'historique de la commande).
- Reste : report sur `refonte-interface`.

## Câbles inclinés dans la commande usine (2026-12-27, déployé en production le 2026-12-27)

- Cause : la commande ne lisait que le dernier DXF de chaque case (X, Y) ; le plan des câbles inclinés, déposé dans la même case, était ignoré sans message. Corrigé : tous les plans DXF d'une case sont lus. Règles et point « À confirmer » : BUSINESS_RULES.md, à côté de la création de la commande depuis les plans ADAPT.
- Corrigé aussi : l'enregistrement d'une commande déjà soumise échouait (erreur 500) quand un tendon s'ajoutait ou se retirait ailleurs qu'en fin de liste.
- Un plan exporté d'ADAPT sans étiquettes donne un seul message clair. Aucune migration.
- Vérifié : 722 tests unitaires et 143 tests d'intégration passés ; types, lint et build web ; plans réels rejoués à l'écran (22 tendons complétés à 27).
- Mise en service : la commande du 2026-12-26 a reçu ses 5 câbles inclinés (22 à 27 tendons, écriture directe en base à la demande de Yassine, tracée dans l'historique de la commande).
- En attente : une dalle a quatre plans sans étiquettes, qui suivent un premier PTTotal (54 câbles) alors que le PTTotal retenu en compte 49 ; l'ingénieur doit dire lequel fait foi. Liste des 54 câbles remise en Excel, au format de la trame d'import.
- Reste : report sur `refonte-interface`.

## Page Étude par jour et en agenda, alertes d'échéance (2026-12-26, branche `prod-bct`, non déployé)

- Fait : bascule Liste et Agenda comme le Planning, « À planifier » en tête, « Chez le client » en bas, filtre par date ; avis la veille, le jour même et en retard, avec leurs destinataires ; une seule alerte avec le Planning. Règles et points « À confirmer » : BUSINESS_RULES.md, « Étude des projets » ; conception : `docs/superpowers/specs/2026-12-26-etude-par-jour-design.md`.
- Aucune migration. La fenêtre de la cloche ne dépasse plus le bas de l'écran au téléphone.
- Vérifié : 715 tests unitaires et 142 tests d'intégration passés ; types, lint et build web ; parcours dans Chromium à 1440 et 390 px ; API de la page en 62 ms (médiane) avec 225 projets dont 150 en étude.
- Non vérifié : vrais téléphones, Safari et Firefox, vraie notification du système (simulée dans le navigateur), données de production.
- Reste : report sur `refonte-interface`.

## Page Étude par projet (2026-12-26, branche `prod-bct`, non déployé)

- Fait : un ingénieur d'étude et une date de livraison par projet, le même composant dans toutes les pages, avancement calculé, page Étude refaite, cloche ; études par dalle, pièces et fond de plan retirés. Règles et points « À confirmer » : BUSINESS_RULES.md, « Étude des projets » ; conception : `docs/superpowers/specs/2026-12-26-page-etude-design.md`.
- Migrations : `EtudeParProjet` (Projets : colonnes, index, reprise de l'ingénieur), `IngenieurEtudeDesBrouillons` (Devis : brouillons alignés, ancien nom gardé dans l'historique), `PiecesEtudeVersDalles` (Fichiers : les pièces passent dans les fichiers de la dalle).
- À la mise en service : aucun projet n'a de date de livraison, à fixer ; un ingénieur ne voit plus que ses projets ; un brouillon peut changer d'ingénieur s'il différait de celui du projet.
- Vérifié : 684 tests unitaires et 137 tests d'intégration passés ; types, lint et build web ; migrations jouées sur une base remplie par la version précédente, fichiers relus à l'identique ; parcours dans Chromium à 1440 et 390 px ; page en 80 ms (médiane) avec 225 projets dont 150 en étude.
- Non vérifié : vrais téléphones, Safari et Firefox, données de production, vrai stockage MinIO.
- Reste : report sur `refonte-interface`.

## Dépassement du devis en pré-exécution (2026-12-25, branche `prod-bct`, non déployé)

- Fait : ratio passif et ancrages comparés, accord du responsable administratif ou du chef de projet avant l'exécution, avis, écrans. Règles et points « À confirmer » : BUSINESS_RULES.md, section 8 ; conception : `docs/superpowers/specs/2026-12-25-depassement-pre-execution-design.md`.
- Migration : `AccordsDepassement` (Devis), une table nouvelle, aucune reprise de données.
- À la mise en service : une dalle déjà plus chère que son devis, sans dossier de plans ni étape 1, est retenue jusqu'à l'accord, même si un motif l'explique. Une hausse relevée depuis plus de sept jours ne donne pas d'avis : elle se voit dans l'onglet.
- Vérifié : 709 tests unitaires et 126 tests d'intégration passés ; types, lint et build web ; données de démonstration jusqu'au bout ; parcours dans Chromium à 1440 et 390 px avec le responsable administratif, l'ingénieur et le dessinateur.
- Non vérifié : vrais téléphones, Safari et Firefox, données de production.
- Constaté, sans lien avec ce lot : à 1440 px, le bouton « Affectation et dossiers » du menu Exécution est coupé au bord du tableau (il faut le faire défiler).
- Reste : report sur `refonte-interface`.

## Messagerie entre utilisateurs (2026-12-24, branche `prod-messagerie`, non déployée)

- Fait : page `/messagerie` (conversations à deux, groupes, fichiers, réception en direct, « Vu », sourdine), cloche et pastille. Règles et points « À confirmer » : BUSINESS_RULES.md, section 16 ; conception : `docs/superpowers/specs/2026-12-24-messagerie-design.md`.
- Migration : `Initial` du module Messagerie, schéma `messagerie`, quatre tables nouvelles, aucune reprise de données.
- Vérifié : 667 tests unitaires et 106 tests d'intégration passés, dont la confidentialité route par route ; types, lint et build web ; parcours dans Chromium à 1440 et 390 px, deux personnes en direct, fil de 160 messages, stockage de fichiers simulé, clavier de téléphone simulé.
- Non vérifié : vrais téléphones et leur clavier, Safari et Firefox, vrai stockage MinIO, données de production, notification du navigateur (bloquée dans l'essai).
- Reste : report sur `refonte-interface`.

## Retours du 24 décembre : planning, circuit d'exécution, dates (2026-12-24, branche `prod-bct`, non déployé)

- Fait : les 11 points de `docs/superpowers/specs/2026-12-24-retours-planning-execution-design.md`. Règles et points « À confirmer » : BUSINESS_RULES.md, sections 1, 4 et 5.
- Migrations (Projets) : `FichiersDallesValides` (trois colonnes sur `dalles`, reprise des dalles engagées, jours prévus à l'année impossible vidés), `ControlePlansExecution` (table `controles_plans`), `DossierPlansRouvert` (deux colonnes sur `versions_plans`).
- À la mise en service : les fichiers d'une dalle sans dossier, étape ni pièce d'étude restent à valider par l'ingénieur ; toute dalle pas encore envoyée au bureau de contrôle attend la validation de l'ingénieur d'exécution, à affecter s'il manque.
- Vérifié : 662 tests unitaires et 93 tests d'intégration passés ; types, lint et build web ; parcours dans Chromium à 1440 et 390 px avec six fonctions, stockage de fichiers simulé ; saisie des dates au clavier, avant et après.
- Non vérifié : vrais téléphones, Safari et Firefox, données de production, vrai stockage MinIO.
- Reste : report sur `refonte-interface`.

## Mes tâches (2026-12-24, branche `prod-bct`, non déployé)

- Fait : page `/taches` (aujourd'hui, liste, calendrier), tag d'un responsable et d'acteurs, commentaires, cloche et mises à jour en direct réservées aux personnes de la tâche. Règles et points « À confirmer » : BUSINESS_RULES.md, section 15 ; conception : `docs/superpowers/specs/2026-12-24-mes-taches-design.md`.
- Migration : `Initial` du module Taches (`20261224121259_Initial`), schéma `taches`, quatre tables nouvelles, aucune reprise de données.
- Vérifié : 653 tests unitaires et 82 tests d'intégration passés ; types, lint et build web ; parcours dans Chromium à 1440 et 390 px avec cinq fonctions, dont le directeur non concerné, le cache hors ligne après changement de personne, et l'agenda du Planning.
- Non vérifié : vrais téléphones, Safari et Firefox, données de production, notification du navigateur (bloquée dans l'essai).
- Reste : report sur `refonte-interface`.

## Informations client : import Word et lien de saisie (2026-12-23, branche `prod-bct`, non déployé)

- Fait : import de la fiche de renseignement et du contrat Word avec contrôle à l'écran ; lien public à usage unique, page `/informations`, réception, doublons, propositions, fiches « À vérifier », cloche, effacement à 30 jours. Règles et points « À confirmer » : BUSINESS_RULES.md, section 3 ; conception : `docs/superpowers/specs/2026-12-23-informations-client-design.md`.
- Migration : `InformationsClient` (Partenaires), deux tables nouvelles et quatre colonnes sur `partenaires`, aucune reprise de données.
- Vérifié : 627 tests unitaires et 66 tests d'intégration passés ; types, lint et build web ; 54 essais d'attaque sur la pile locale (Caddy avec le fichier de production, web construit, API en mode Production) ; parcours complet à 1440 et 390 px dans Chromium.
- Non vérifié : Safari et Firefox, vrais téléphones, données de production, site en HTTPS derrière le serveur réel, `next dev` avec la politique de sécurité de la page.
- Reste : report sur `refonte-interface`.

## Planning des demandes (2026-12-23, branche `prod-bct`, non déployé)

- Fait : menu Planning (liste, agenda mois et semaine), affectation, états, alertes dans le planning et la cloche, passage en projet avec les fichiers, envoi automatique par le devis. Règles et points « À confirmer » : BUSINESS_RULES.md, section 4 ; conception : `docs/superpowers/specs/2026-12-23-planning-demandes-design.md`.
- Migration : `PlanningDemandes` (Projets), deux tables nouvelles, aucune reprise de données.
- Vérifié : 567 tests unitaires et 51 tests d'intégration passés ; types, lint et build web ; parcours complet dans le navigateur à 1440 et 390 px, avec un stockage de fichiers simulé.
- Non vérifié : vrai stockage MinIO, données de production, vrais téléphones, notification du navigateur (bloquée dans l'essai).
- Reste : report sur `refonte-interface`.

## Circuit du bureau de contrôle et droits du directeur (2026-12-22, branche `prod-bct`, non déployée)

- Fait : bordereau, envoi déclaré, réponse avec rapport, autant de fois que nécessaire, étape 2 faite par la réponse ; bordereau réservé au dessinateur affecté et à quatre fonctions ; directeur admis partout par un point central ; dalle commentée supprimable ; ingénieur du devis sans nouvelle relecture. Règles et points « À confirmer » : BUSINESS_RULES.md, sections 1, 4, 5, 8 et 9.
- Migration : `EnvoisBureauControle` (Projets), avec reprise des dates d'envoi notées auparavant.
- Vérifié : 547 tests unitaires et 40 tests d'intégration passés ; types, lint et build web ; parcours complet dans le navigateur (refus, second envoi, validation, deux dalles sur un bordereau) à 1440 et 390 px, avec un stockage de fichiers simulé.
- Non vérifié : vrai stockage MinIO, données de production, vrais téléphones.
- Constaté, sans lien avec ce lot : `scripts/donnees-demo.py` s'arrête à la mise en tension, parce que le CR se choisit parmi les chefs de région depuis le 2026-12-03 et que la démonstration n'en crée pas.

## Fiche projet réorganisée (2026-12-22, branche `prod-fiche-projet`, non déployée)

- Fait : onglets par métier, messagerie flottante en direct, remarques de dalle à trois niveaux, proposition de contrat puis d'ingénieur d'exécution, bordereau BCT ouvert aux dessinateurs, surfaces ADAPT arrondies au m², fin de la comparaison devis / commande usine. Règles et points « À confirmer » : BUSINESS_RULES.md, sections 4, 5, 8 et 9.
- Migrations : `FermetureEcartsCommandeUsine` (Devis), `MessagerieEtRemarquesDalles` (Projets). Au premier démarrage, les projets qui ont un contrat non annulé passent En réalisation.
- Vérifié : 539 tests unitaires et 35 tests d'intégration passés ; types, lint et build web ; parcours dans le navigateur sur une base à part, à 1440 et 390 px, avec un stockage de fichiers simulé.
- Non vérifié : vrai stockage MinIO, vraies données de production, passage derrière Nginx Proxy Manager, vrais téléphones.

## Base de référence (vérifiée le 2026-10-23)

- Web : `npm ci`, `npm run lint` et `npm run build` sans erreur (Next.js 15.5.28).
- Backend : `dotnet test backend/Progix.sln` dans le conteneur SDK .NET 8 : 0 erreur, 0 avertissement, **111 tests passés** (2026-10-28, dont l'évaluation des formules de la trame de calcul). Aucune vulnérabilité NuGet connue (`dotnet list package --vulnerable --include-transitive`).
- `docker compose up --build` : les 6 modules démarrent, migrations appliquées, `/api/health` OK.
- Données de démonstration chargées sans erreur : le script parcourt par l'API les 11 étapes, les validations, BL, factures, règlements, avoirs et dépenses.

## Tableau de bord élargi (2026-11-22)

- Les KPI du négoce (ventes directes, achats, stock) ont été retirés avec le reste du négoce le 2026-11-24 ; ils sont sur la branche `negoce`.
- Reste en place pour le post-tension : `creances` dans `/api/tableau-de-bord` de Facturation, `montantEnAttente` dans celui des Devis, `dalles` (total, réalisées, en cours, par étape) dans celui des Projets, et la carte `tableau-de-bord/carte.tsx` qui les affiche sur le tableau de la direction.

## Menu latéral en accordéon (2026-11-22, non commité)

- `web/src/lib/nav.ts` : `groupesPour` renvoie aussi l'icône du domaine et un indicateur `plat` (Suivi, Réglages et tout groupe d'une seule entrée restent à plat). `web/src/app/(app)/layout.tsx` : rubriques repliables, une seule ouverte à la fois, la rubrique de la page ouverte s'ouvre d'elle-même ; compteur d'entrées, ou total « à traiter » en orange quand il y en a ; barre repliée en icônes inchangée. Maquette validée : proposition B. Vérifié par captures avec le compte directeur de démo ; lint, types et build OK. Aucune règle métier touchée.

## Session du 2026-11-22 (non déployée)

- Plusieurs commandes par dalle, cycle de vie, rôle gestionnaire de stock, modification tracée, import des plans de câblage DXF (lecture validée sur les plans réels Mk4-847 : 22 câbles X, 9 Y, 313,72 m, surface 230,45 m² égale au Floor Area du PTTotal), icônes d'écart de surface, facturation sur la surface de la dalle. Détail : BUSINESS_RULES.md section 7 et DECISIONS.md (2026-11-22).
- Vérifié : `dotnet test` 354 tests passés, `npm run lint` et `npm run build` sans erreur. **Non essayé dans le navigateur ni avec une base** : la migration `CommandesMultiples` et les nouveaux écrans (commandes, import DXF, logistique par commande) restent à essayer avec les données de démonstration.
- Recoupement DXF / PTTotal tendon par tendon (non commité) : sur les plans réels, 9 tendons voisins ont une longueur inversée côté DXF (association étiquette / câble ambiguë entre câbles parallèles proches) ; le PTTotal fait foi. À améliorer : l'association des étiquettes du DXF. Sans PTTotal conservé avec la dalle, repli sur le recoupement par système. Le test sur plans réels est conditionné par la variable `PROGIX_DXF` (les plans clients ne sont pas versionnés).
- Les devis en brouillon voient leurs ancrages changer (1 par tendon, correction du 2026-11-24 de la décision à 2 par tendon) à la prochaine reprise des données ADAPT.

- Forfait fixe par type de construction (non commité) : champ dans Paramétrage, priorité projet, type, grille ; 365 tests passés, lint et types web sans erreur ; migration `ForfaitFixeTypeConstruction` à appliquer ; écrans non essayés dans le navigateur.

- Variantes de devis, duplication et validation unique (non commité) : migration `VarianteDevis`, 370 tests passés, lint et build web sans erreur ; écrans non essayés dans le navigateur.

- Lot du 2026-11-22 soir (non commité) : relecture des brouillons, suppression, devis signé, variante sur projet lancé, ZIP renommé, retours de navigation, suivi et pièce signée du contrat, IF et ITP non bloquants, images chèque et effet, fichiers par dalle, plan du bordereau prérempli. Migrations `RelectureDevis` et `SuiviContrat`. 387 tests passés, lint et build web sans erreur, parcours vérifiés par appels API sur Postgres local. **Non essayé** : dépôts de fichiers (pas de MinIO en local) et rendu visuel des écrans. Hypothèses à confirmer : voir DECISIONS.md.

## Terminé

- Six modules backend : Identity (1 migration), Partenaires (2), Projets (27), Devis (6), Fichiers (3), Facturation (19).
- Partie commerciale, trésorerie, suivi de chantier en 11 étapes, logistique et stock, PDF signés, QR de vérification, courriels aux directeurs, PWA.
- **2026-10-23, règles tranchées et appliquées** (vérifiées sur l'API locale) : tolérance EN 13670 ; refus de modifier la surface d'une dalle chiffrée dans un devis envoyé, expiré ou validé ; situation financière et reste dû du projet ; doublons probables par nom ou téléphone ; validations par rôle et validation chantier de l'injection (migration `20261023090000_ValidationChantierInjection`).
- **2026-10-23, qualité** : projet de tests `backend/tests/Progix.Tests` (calcul du devis, étapes et validations, tension EN 13670, commande usine et import des tendons, facture : réglé, effets, avoirs, statuts, montants en lettres) ; workflow `.github/workflows/ci.yml` (pas encore poussé) ; dépendances vulnérables corrigées (MailKit, Newtonsoft.Json, Pkcs, Next.js) ; avertissement CS8604 et commentaire de `EtapeTrace` corrigés.
- 2026-10-23 : mot de passe du compte `directeur` de la base **locale** changé (les comptes de démonstration gardent le leur).
- **2026-10-28, demandes métier** (vérifiées sur l'API locale et, pour les écrans Paramétrage et Clients, dans le navigateur) :
  - devis : ratios, systèmes et import Excel fermés à l'administrateur (remplacé l'après-midi par la consultation seule, voir ci-dessous) ;
  - niveaux des dalles paramétrables en liste libre (migration `20261028082554_NiveauxDalle`, 46 niveaux d'origine repris) ;
  - page Paramétrage sur toute la largeur, en deux colonnes ;
  - import Excel des clients et partenaires avec trame, aperçu et contrôle des doublons. Le test a créé 3 partenaires d'exemple dans la base **locale** (Immobilière Exemple SARL, M. Youssef Bennani, Bureau d'études exemple).
- **2026-10-28 après-midi, second lot** (vérifié sur l'API locale ; Paramétrage, Niveaux et fiche de devis regardés dans le navigateur) :
  - types de construction paramétrables, en liste déroulante sur le projet ; commercial choisi sur le projet et repris par ses devis (migration `TypesConstructionEtCommercial`, reprise du commercial sur les 10 projets de démonstration) ;
  - grille unique des forfaits par tranche de surface totale du devis (migration `ForfaitsEtIngenieur`) ; grille initiale 0 m² → 100, 10 000 m² → 85, **à ajuster** ;
  - ingénieur du devis ; ingénieur de réalisation unique dans l'équipe ;
  - « Annulé » affiché « Rejeté », rejet réservé au responsable administratif, au chef de projet et au directeur ;
  - administrateur en consultation seule sur les devis (API 403, écran en lecture seule, plus de bouton « Nouveau devis ») ;
  - page « Niveaux des dalles » dans le menu (directeur, chef de projet) ;
  - trame de calcul Excel du devis avec formules, réimportable (2 lignes sur 2 relues sans erreur) ;
  - script de démonstration adapté (commercial sur le projet, ingénieur sur le devis, devis établis sans l'administrateur).
  - Données de vérification créées dans la base **locale** : type « Bâtiment industriel », « Projet de vérification » avec un devis rejeté DEV-00007-2026 et le devis DEV-00008-2026 (v1 remplacée, v2 en brouillon).
- **2026-10-28 soir** : « Type d'ancrage » au lieu de « nombre de torons » ; liste fermée S1, S2, S3, S4, S7, S9, S12, S15 sur le devis, sa trame, son import et la commande usine ; surface modifiable depuis la grille du devis (enregistrée sur la dalle). Vérifié sur l'API (S5 refusé, S12 accepté, surface 60 → 75,5 sur la dalle, refus après envoi du devis) et à l'écran. Un défaut trouvé pendant la vérification a été corrigé : un devis ouvert avant une modification faite sur la fiche des dalles réécrivait l'ancienne surface.

- **2026-10-28 fin de journée** : logos et icône PROGIX intégrés (menu, connexion, vérification publique, icônes PWA et navigateur ; service worker passé en `progix-v2` pour renouveler les icônes en cache) ; vidéo de chantier en fond de la page de connexion (`web/public/medias/chantier-dalle.mp4`, désactivée si l'utilisateur demande moins d'animations) ; bandeau d'accueil du tableau de bord. Vérifié dans le navigateur par lecture de la page (vidéo lue, images chargées, bandeau affiché) ; les captures d'écran de Chrome ne répondaient plus à ce moment-là.
- **2026-10-28** : impression du brouillon de devis (bouton « Imprimer le brouillon », PDF marqué BROUILLON sans signature) ; ratios actif et passif retirés du PDF. Vérifié sur le texte des PDF générés (brouillon et devis validé signé).
- **2026-10-28** : import des exports ADAPT (PTTotal, RebarTotal) sur la fiche de la dalle, création des dalles par niveaux cochés, bouton « Reprendre les données ADAPT » dans un devis brouillon, envoi refusé si une dalle n'a pas de surface. Migration Projets `AdaptDalles`. 116 tests. Vérifié avec les fichiers réels du projet SOHAUS IMM A J1 (PH-2EME) : ratio actif 1,74, ratio passif 12,85, S1 64 câbles / 1 852,07 m, S2 2 / 55,76 m, S3 6 / 191,49 m.
- **Écart tranché (2026-11-17)** : la gaine reprise dans le devis est désormais Tendon/Duct Length (référence : retour de l'ingénieur chargé du test) ; Strand Length, déjà multipliée par le nombre de torons, n'est plus qu'une information. La formule du prix est inchangée. Les brouillons gardent leurs anciennes valeurs jusqu'à « Reprendre les données ADAPT » ; les devis émis ne bougent pas.
- **2026-10-28** : paiements par dalle (saisie ventilée, taux de paiement par dalle pour les rôles financiers, reçu imprimable avec détail par dalle, remboursement d'un trop-perçu sur la dalle), statut des factures déduit par imputation, factures uniquement sur BL (acompte supprimé), surface saisie sur la commande usine reprise sur BL et facture. Migrations Facturation `PaiementsParDalle` et Projets `SurfaceCommande`. 126 tests. Vérifié par l'API (refus, droits par rôle, imputation, situation, reçu PDF) et à l'écran. Les 17 paiements de démonstration ont été repris au prorata ; un paiement d'essai REC-00011-2026 a été saisi puis annulé.
- **Points à surveiller (2026-10-28)** : la reprise des parts de facture relit toutes les factures à chaque démarrage tant qu'une facture d'acompte n'a pas retrouvé son devis validé ; à alléger si le volume grandit. La saisie des paiements n'est plus possible depuis l'écran Facturation (consultation et lien vers le projet).
- **2026-10-28** : page Performance enrichie de graphes (composants maison `web/src/components/graphes.tsx`, sans bibliothèque) : dalles finies par dessinateur et par mois, surface suivie par ingénieur, projets suivis par mois, production par an, état des paiements par mode et encaissé par mois et par mode (nouvelle route `/api/statistiques/paiements`, rôles qui voient les montants). Palette des modes validée (daltonisme).
- **2026-11-11, refonte visuelle et confort d'usage (web seulement, aucune règle métier touchée)** : polices IBM Plex Sans et IBM Plex Sans Condensed (chargées par `next/font/google`, les paquets `@fontsource-variable` sont retirés) ; menu groupé par domaine, repliable (choix gardé sur l'appareil) et en tiroir sous 1024 px ; recherche globale Ctrl+K ou « / » (`web/src/components/recherche.tsx` : pages, projets, devis, clients, fiches récentes, « Nouveau projet ») ; bandeau d'accueil avec le tracé du câble (`trace-cable.tsx`) ; avancement des dalles dans la liste des projets et dans l'en-tête de la fiche projet ; onglets de la fiche projet fixes au défilement ; étapes du suivi reliées par un trait ; blocs d'attente (`ui/attente.tsx`) à la place de « Chargement... » ; en-têtes de tableaux en minuscules ; repère de focus commun. Corrigé au passage : le filtre `?statut=` du lien « Projets par statut » du tableau de bord était ignoré par la liste des projets. Vérifié : `npm run lint`, `npm run build`, et captures d'écran avec une API simulée (tableau de bord, projets, fiche projet, suivi, recherche, menu replié, largeur téléphone). **Pas encore regardé avec la base réelle ni les données de démonstration.**
- **2026-11-11, menu Étude** : une étude par dalle (migration Projets `EtudesDalles`), affectation de plusieurs ingénieurs par l'ingénieur en chef, le chef de projet ou le directeur, dépôt des quatre pièces (coffrage, fond de plan, sortie ADAPT, plan de principe), clôture par un ingénieur affecté, réouverture par les responsables. Écran `web/src/app/(app)/etudes/page.tsx`, API `/api/etudes` (`EtudesEndpoints.cs`). 138 tests. Vérifié sur une base PostgreSQL locale par un script Node jouant cinq rôles (affectation, refus par rôle, filtres, clôture, pièces figées, réouverture) et à l'écran. Le dépôt réel d'un fichier a été vérifié ensuite, avec la génération du fond de plan.
- **2026-11-11, génération du fond de plan** : bouton « Générer depuis le plan de coffrage » dans la fiche d'étude (`web/src/app/(app)/etudes/fond-plan.tsx`), API `/api/etudes/{dalle}/fond-plan/analyse` et `/deposer` (`FondPlanEndpoints.cs`), règles dans `Application/FondPlan.cs`, lecture et écriture dans `Infrastructure/PlanCoffrageDwg.cs`. 156 tests, dont 18 sur le fond de plan avec des plans construits dans le test. Vérifié de bout en bout sur une base PostgreSQL et un stockage S3 simulé (moto), avec les plans réels : dépôt par morceaux d'un DWG de 16 Mo, analyse (2 s pour 1,7 Mo, 8 s pour 16 Mo, puis 0,1 s une fois le plan en mémoire), correction d'un rôle, dépôt du DXF, relecture du DXF par un second lecteur (ezdxf), refus par rôle, fichier non AutoCAD et DWG illisible. Résultats sur les trois projets, comparés aux fonds de plan des ingénieurs : dalles 5 sur 5, poteaux 53 sur 53 (un faux poteau sur Assanaoubar), voiles et réservations partiels. **Non vérifié : l'import du DXF dans ADAPT Builder 2018 et son ouverture dans AutoCAD 2021.** Les plans des clients ne sont pas dans le dépôt.
- Dossiers non suivis laissés en place : `logos_icons/` et `web/files/` (sources identiques, copiées dans `docs/marque/`) : à supprimer après accord.
- **2026-11-11, habilitations par fonction** : bloc « Habilitations par fonction » dans le Paramétrage (`web/src/app/(app)/parametrage/habilitations.tsx`), réservé au directeur et au chef de projet. Pour chaque fonction, un niveau par module (aucun accès, lecture, écriture) sur 13 modules ; fonctions créables à partir d'une fonction de référence (elles en héritent les validations de chantier, les signatures et les actions fixes) ; le directeur garde tout et ne se règle pas. Devis, clients, livraisons, facturation, trésorerie et logistique peuvent être ouverts à n'importe quelle fonction ; les autres modules ne peuvent qu'être restreints par rapport à la fonction de référence. Règles dans `Progix.SharedKernel/Habilitations.cs` (contrôle de chaque requête selon son chemin), réglages dans `identity.habilitations` (seuls les écarts sont enregistrés), API `/api/habilitations`, migration Identity `Habilitations`. Les menus viennent maintenant des droits (`web/src/lib/nav.ts`), avec un bandeau « Lecture seule » et un panneau de refus. 195 tests. Vérifié sur une base PostgreSQL locale : script Node de 31 contrôles (restriction, ouverture, plafond, fonction créée affectée à un utilisateur et affectable aux études, renommage, suppression, refus), puis parcours de tous les écrans avec les 12 comptes de démonstration, comparé au relevé d'avant : menus identiques, aucun nouveau refus. **Limites connues** : en lecture seule, les boutons d'écriture restent affichés sur la plupart des écrans (le serveur refuse avec un message clair) ; seul l'écran Clients les masque. Les tableaux de bord et les fichiers ne dépendent d'aucun module.
- **2026-11-11, fond de plan, comparaison sur Assanaoubar PH 3e étage** (plan de coffrage R+3 du 21-10 contre le fond de plan de l'ingénieur `PH 3EME.dwg`) : dalle et 8 poteaux sur 8 dès le départ ; voiles 5 sur 10 avant correction. Trois corrections dans `FondPlan.cs` : un rectangle dessiné dans l'épaisseur d'un voile de cage est une ouverture qui coupe ce voile ; les voiles d'une cage ne se recouvrent plus aux angles (le côté percé garde l'angle) et gardent l'épaisseur exacte ; deux calques différents ne se fondent plus en un seul voile. Décision métier du même jour : un calque de hachures sans autre précision (`HACHURES`, `Hachure`) est proposé « Ignoré » et l'ingénieur le réactive au besoin ; `HACHURE POT.V` reste proposé en voiles. Après correction : voiles 10 sur 10, rien en trop. Conséquence connue : sur Villa Anfa, le voile porté par le calque `Hachure` n'est plus proposé d'office. Réservations 2 sur 5 : les trois manquantes ne sont dessinées nulle part dans le plan de coffrage. 199 tests. Poteaux et dalles inchangés sur Villa Anfa et Villa Karima.
- **2026-11-11, fond de plan, plan Hotel Oasis PH 3e étage** : le plan n'était pas reconnu (« Aucun niveau n'a été trouvé », 3 calques vus). Deux causes : le fichier se déclare en millimètres alors qu'il est dessiné en mètres (tout devenait mille fois trop petit), et les poteaux et réservations sont des blocs, que la lecture ignorait. Corrigé dans `PlanCoffrageDwg.cs` (lecture des blocs imbriqués avec échelle, rotation et miroir, éléments visibles seulement ; unité déduite par `FondPlan.Echelle`) et `FondPlan.cs` (poteau rectangulaire jusqu'à quatre fois plus long qu'épais, voiles en équerre séparés, contours en double écartés, calque « Ouverture voile » ignoré, codes de mise en forme des titres). Résultat sur Oasis : dalle 371,4 m², 15 poteaux dont un rond, 14 voiles, 10 réservations, contrôlé à l'œil sur le plan, sans fond de plan d'ingénieur pour comparer. Résultats inchangés sur Assanaoubar, Villa Anfa et Villa Karima. 209 tests. Règle des quatre fois et reprise de toutes les réservations confirmées le même jour.
- **2026-11-11, menu Exécution (étape 1 sur 2)** : écran `web/src/app/(app)/execution/page.tsx` à deux onglets, « Dalles à traiter » (états, filtres, fiche avec dessinateurs, jour prévu, dossiers et leurs fichiers) et « Suivi par jour » (semaine par semaine). Côté serveur : `Projets/Domain/ExecutionDalle.cs`, `Endpoints/ExecutionEndpoints.cs` (`/api/execution`), table `affectations_execution`, colonnes de suivi sur `versions_plans` (état, clôture, surface et dessinateurs relevés, motif d'arrêt, date d'envoi), migration `ExecutionDalles` qui reprend le dessinateur de chaque dalle et marque terminées les versions déjà remplacées ou validées. Module d'habilitation « exécution », qui remplace « répartition des dessinateurs » (treize modules). 220 tests. Vérifié sur une base locale : scénario Node de 35 contrôles (droits, affectations multiples, EXE puis MODIF, arrêt et reprise, clôture, envoi, étape 1, ancien réglage, compteurs), reprise de la migration rejouée sur des lignes réelles dans une transaction annulée, captures des trois vues. **Reste (étape 2)** : l'évaluation des dessinateurs sur la page « Performance des dessinateurs », avec les dates d'arrivée et de départ sur la fiche utilisateur et les paramètres du score. La page « Répartition des dessinateurs », son module d'habilitation et ses deux points d'accès sont retirés à votre demande : le jour prévu se règle dans la fiche Exécution. Les deux classeurs fournis contiennent des mots de passe en clair : ils ne sont pas dans le dépôt et n'ont pas été recopiés.
- **2026-11-11, signature sans mot de passe** (à votre demande) : signer un devis, un contrat, un bon de livraison, une facture, un avoir, un courrier ou une fiche de chantier ne demande plus de ressaisir son mot de passe ; un bouton « Signer » suffit, et valider l'étape Injection signe la fiche au nom de l'exécutant. Les rôles autorisés à signer, le nom, la date et le QR code de vérification ne changent pas. **Inchangé** : le mot de passe reste demandé pour enregistrer un paiement ou un remboursement (ce n'est pas la signature d'un document), à confirmer.
- **2026-11-11, menu Chantier** : écran `web/src/app/(app)/chantier/page.tsx` (états, recherche, filtre par chef de chantier, étape en cours et ce qui la retient, chefs de chantier du projet, dépenses du chantier ; une ligne ouvre le suivi de la dalle existant). Côté serveur : `Projets/Domain/ChantierDalle.cs`, `Endpoints/ChantierEndpoints.cs` (`/api/chantier`), sans nouvelle table (les affectations par projet existantes servent). Module d'habilitation « chantier » (quatorze modules) ; le module Projets est fermé par défaut au responsable des chantiers et aux chefs de chantier et peut leur être rouvert (`Rouvrable`). Le contrôle d'accès laisse passer le suivi d'une dalle et les dépenses par le module Chantier (`Habilitations.Alternative`), et vérifie qu'un chef de chantier est affecté au projet. Le tableau de bord des chantiers renvoie vers le menu Chantier. 240 tests. Vérifié sur une base locale : scénario Node de 27 contrôles (menus, visibilité, affectation, accès hors chantier refusé, étape 3, lecture seule, réouverture de Projets, retrait), captures des écrans en responsable et en chef de chantier, largeur téléphone. **Conséquences à connaître** : les chantiers n'ont plus la fiche du projet (remarques, partenaires, documents) tant que le menu Projets ne leur est pas rouvert ; les étapes non testées de bout en bout ici (5 à 11) passent par les mêmes points d'accès que l'étape 3.
- **2026-11-11, performance en deux pages** (à votre demande) : `/performance/dessinateurs` et `/performance/ingenieurs`, deux entrées de menu, deux modules d'habilitation (`performance_dessinateurs`, `performance_ingenieurs`, quinze modules au total) et deux points d'accès (`/api/statistiques/performance/dessinateurs` et `/ingenieurs`). Le dessinateur en chef n'a que la première, l'ingénieur en chef que la seconde, la direction les deux. L'ancienne adresse `/performance` renvoie vers la page ouverte à la personne. L'état des paiements de l'année passe en bas de la Trésorerie (`components/etat-paiements.tsx`). Migration Identity `PerformanceSeparee` : un réglage enregistré sur l'ancien module est repris sur les deux. 242 tests ; pages vérifiées dans le navigateur pour le dessinateur en chef, l'ingénieur en chef, le directeur et le responsable administratif. L'évaluation des dessinateurs (étape 2 du menu Exécution) ira sur la page des dessinateurs.
- **2026-11-11, paramétrage en onglets** (à votre demande) : la page `web/src/app/(app)/parametrage/page.tsx` range ses dix blocs en quatre onglets, « Utilisateurs et accès » (utilisateurs, habilitations), « Entités », « Projets et devis » (types de construction, valeurs proposées, grille des forfaits) et « Chantier » (mise en tension, coulis, accessoires de commande usine, catégories de dépense). Un onglet sans bloc ouvert à la personne ne s'affiche pas (le responsable logistique n'a pas le premier) ; l'onglet figure dans l'adresse (`/parametrage#chantier`) ; les blocs restent montés, une saisie en cours n'est pas perdue en changeant d'onglet. Aucun changement côté serveur. Vérifié dans le navigateur pour le directeur, le chef de projet et le responsable logistique, et en largeur téléphone.
- **2026-11-11, fiche du devis en étapes (étape 1 sur 3 livrée)**, d'après la maquette validée (liste, fichiers ADAPT, chiffrage, impression) : la fiche d'un devis porte deux étapes, « Fichiers ADAPT » (`web/src/app/(app)/devis/[id]/fichiers-adapt.tsx`) et « Chiffrage » (l'écran d'avant, inchangé). Étape 1 : dépôt groupé des PTTotal et RebarTotal de toutes les dalles (`POST /api/projets/{id}/dalles/adapt`), lecture d'un export seul, rattachement par la surface ou choix de la dalle quand il y a doute, remplacement par ligne, fichiers d'origine conservés et rouvrables, « Générer le chiffrage ». Règles dans BUSINESS_RULES.md §8. Migration Projets `ExportsAdaptConserves` (vide : identifiants de fichiers dans le JSON de la dalle). 251 tests passés. Vérifié sur l'API locale avec le vrai PTTotal de Villa Mafaz (230,45 m², ratio 2,18, S1, S2, S4) et dans le navigateur (ingénieur, largeur téléphone). **Reste à faire** : étape 2 (bandeau « généré depuis les fichiers », valeurs modifiées à la main signalées avec la valeur ADAPT), étape 3 (aperçu du PDF, contrôles avant envoi, actions dans l'ordre), liste des devis (filtre « À chiffrer », colonne Avancement). Pas encore en production.
- **2026-11-11, filtres des devis, commandes à créer, chiffres du menu** (à votre demande, règles dans BUSINESS_RULES.md §7 et §8) : liste des devis filtrable par ingénieur, commercial, projet et date, colonne Ingénieur, vue par défaut d'un ingénieur sur ses devis et ceux sans ingénieur (`GET /api/devis` : `ingenieur`, `sansIngenieur`, `commercial`, `du`, `au` ; `GET /api/devis/filtres`). Logistique : état « À commander » et bouton « Créer la commande » qui ouvre le suivi de la dalle (`LogistiqueEndpoints.DallesACommander`). Menu : chiffres à traiter (`GET /api/a-traiter` dans Projets, `GET /api/devis/a-traiter`), relus à chaque changement de page. Vérifié sur l'API locale avec les dix comptes de démonstration et dans le navigateur. Pas de test unitaire ajouté : ce sont des requêtes sur la base, et il n'y a pas encore de tests d'intégration. Pas encore en production.
- **2026-11-12, évaluation des dessinateurs (étape 2 du menu Exécution)** : bloc « Évaluation des dessinateurs : rendement par jour » en bas de `/performance/dessinateurs` (`web/src/app/(app)/performance/dessinateurs/evaluation.tsx`), avec objectifs, médianes, tableau des personnes en cours, tableau des personnes parties, répartition par niveau, explication du score et réglages. Dates d'arrivée et de départ sur la fiche d'un utilisateur. `GET /api/statistiques/performance/dessinateurs/evaluation`, `PUT .../evaluation/parametres`. 267 tests passés, dont 16 qui retrouvent les scores, rangs et niveaux du classeur d'origine. **À faire par le métier** : renseigner les dates d'arrivée (et de départ) des dessinateurs, sans quoi personne n'est calculé. Pas encore en production (deux migrations).
- **2026-11-12, devis à créer** (à votre demande) : les projets sans devis apparaissent dans la liste des devis (état « À créer », bouton « Créer le devis »), `GET /api/devis/a-creer`, contrat `IProjetsLookup.SansDevisAsync`. Vérifié sur l'API locale et dans le navigateur (directeur, ingénieur). Pas encore en production.
- **2026-11-12, notifications de changement d'étape** (à votre demande, règle dans BUSINESS_RULES.md §5) : cloche dans l'en-tête avec les avis des sept derniers jours, notification du navigateur pour chaque nouvel avis tant que PROGIX est ouvert, par fonction et par projet affecté. 273 tests passés (6 nouveaux sur qui est prévenu de quoi). Vérifié sur l'API locale avec les dix comptes et dans le navigateur (étape rouverte par le directeur, notification reçue par le responsable administratif dans la minute). **Non fait** : notification à l'affectation d'une personne, push application fermée. Pas encore en production.
- **2026-11-12, fiche du devis : étapes 2 et 3, avancement, notification d'affectation** : étape 2 avec bandeau et cases signalées quand la saisie s'écarte des fichiers ADAPT (`devis/[id]/page.tsx`) ; étape 3 « Impression et envoi » (`devis/[id]/impression.tsx`) avec aperçu du PDF (`GET /api/devis/{id}/pdf?apercu=true`, affiché dans la page au lieu d'être téléchargé), contrôles avant envoi, envoi, signature ; les boutons d'impression, d'envoi et de signature et les plans de principe ont quitté l'en-tête pour l'étape 3. Colonne « Avancement » dans la liste des devis. Avis d'affectation dans les notifications. 277 tests passés. Vérifié dans le navigateur de bout en bout (modification signalée, enregistrement, envoi, signature). **Non vérifié** : le rendu du PDF dans le cadre, le navigateur d'essai sans écran n'ayant pas de lecteur PDF ; un lien « ouvrir dans un nouvel onglet » est sous le cadre. **La maquette de la fiche du devis est entièrement développée.**
- **2026-11-13, documents du devis et dossier ZIP** (à votre demande) : le bloc de dépôt des documents joints, déplacé par erreur dans l'étape 3 la veille et donc introuvable sur un brouillon, revient dans l'en-tête de la fiche, visible à toutes les étapes. Nouveau `GET /api/devis/{id}/dossier.zip` (devis, conditions d'offre, documents joints), bouton « Télécharger le dossier (ZIP) » à l'étape 3. `DocumentsPdf.Devis` sait rendre le devis seul ou les conditions seules. 282 tests passés. Vérifié dans le navigateur et en ouvrant les deux ZIP (brouillon et signé).
- **2026-11-13, ratios moyens du devis** (à votre demande) : ligne de pied sous les dalles de la fiche (surface totale, ratio actif moyen, ratio passif moyen, total HT) ; ligne « Ratio moyen des aciers passifs » dans les conditions d'offre du PDF, donc aussi dans le PDF des conditions du dossier ZIP. 284 tests passés. Vérifié à l'écran et dans le PDF d'un devis signé (4,84 kg/m², recalculé à la main).
- **2026-11-14, retours de la séance du vendredi** (commité 21f4212, en production depuis le 2026-11-15) : forfait propre au projet (champ sur la fiche, remplace la grille dans le calcul des devis et la trame Excel) ; niveau Mezzanine ; huit modules d'habilitation « éléments du projet » et nouveaux droits d'origine de l'ingénieur et de l'ingénieur en chef ; répartition des ingénieurs à trois niveaux (affectation par l'écriture du module) ; boutons de gestion des types de construction, des commerciaux et de la grille des forfaits depuis la fiche du projet ; ratio passif moyen saisi (pied du devis, seul imprimé s'il existe). Migrations `ForfaitPropreEtMezzanine` (Projets, avec SQL de données) et `RatioPassifSaisi` (Devis). 310 tests passés, lint et build web sans erreur. Vérifié sur l'API locale par rôle (ingénieur autorisé / refusé, dessinateur refusé, ingénieur en chef sur la répartition, forfait propre 77 puis retour grille, ratio saisi sur le PDF) et à l'écran (fiche, formulaire, fenêtres de gestion, habilitations). Non essayé : réinitialisation du mot de passe d'un commercial créé par le bouton, ni un vrai navigateur sur téléphone.
- **2026-11-17, suites des retours (non commité à ce stade)** : création des dalles par niveaux ouverte à l'ingénieur (la route relève du module « Gestion des dalles ») ; gaine du devis lue dans Tendon/Duct Length (commité b9707f1) ; module « Création des projets » (ingénieurs et fonctions commerciales) et module « Niveaux des dalles » accordable, avec bouton « Ajouter » pour les niveaux à la création d'une dalle et libellé « Ajouter » sur les boutons des types et des commerciaux. 314 tests passés, lint et build web sans erreur ; essai local par rôle (ingénieur crée client, projet, niveau, dalles par niveaux ; refus de la suppression ; dessinateur refusé) et captures en ingénieur. Pas de migration.
- **2026-11-19, suppression d'une dalle créée par erreur (non commité à ce stade)** : route `DELETE /api/projets/{id}/dalles/{did}` et bouton dans la fiche de la dalle ; refusée si la dalle est engagée (chantier, ADAPT, étude, devis, facturation). 322 tests passés, lint et build sans erreur ; essai local (ingénieur supprime une dalle vierge, dessinateur refusé, refus pour étapes faites, dessinateur affecté, devis). Le bouton « Ajouter » pour créer un niveau depuis la création d'une dalle est celui du commit 7946156. Pas de migration.


## Production

- `progix.bacybrains.com` (VPS Contabo, dossier `/opt/apps/progix`, dépôt git) tournait le commit `e5fed3a` le 2026-11-11, avec deux modifications locales non committées (routes des utilisateurs en `""`, mot de passe sans majuscule obligatoire), reprises dans le dépôt le même jour. Sauvegarde manuelle faite le 2026-11-11 à 21 h 47 ; aucune sauvegarde nocturne n'était programmée. **Mise à jour faite le 2026-11-11 vers 22 h** au commit `53c7412` (`git stash` des deux réglages locaux, `git pull --ff-only`, `docker compose -f docker-compose.prod.yml --env-file .env up -d --build`) : l'API a redémarré sans erreur, les nouvelles routes (études, exécution, chantier, habilitations, performance séparée) répondent et l'ancienne route de répartition des dessinateurs est introuvable, constaté de l'extérieur. Restent à faire sur le serveur : contrôle à l'écran par un utilisateur, sauvegarde nocturne (crontab), copie des sauvegardes hors serveur, clés DataProtection persistées, 33 mises à jour système en attente. `deploiement/env.production.exemple` annonce encore majuscule et symbole : à corriger sur demande.

## En cours / à reprendre

- Écrans du 2026-10-23 (situation financière, avertissement de doublon, fiche de tension, boutons de validation), fiche projet (liste des types, commercial), devis en rôle administrateur et ouverture de la trame dans Excel : vérifiés par l'API, le build et les tests, **pas encore regardés à l'écran**.
- Brouillons de devis existants : leur forfait est recalculé avec la nouvelle grille à leur prochain enregistrement (ex. une villa passe de 120 à 100 DH/m² avec la grille initiale).
- Refonte visuelle du 2026-11-11 : à contrôler à l'écran avec les données de démonstration, sur chaque rôle. Les écrans devis, facturation, livraisons, trésorerie, logistique, répartition, performance et paramétrage n'ont reçu que les changements communs (police, menu, tableaux, fenêtres), sans retouche écran par écran.
- Après récupération de cette version : reconstruire le service web (`docker compose up --build`), `package.json` ayant changé.

## Pas commencé

- (Sans objet depuis le retrait du 2026-12-26.) Fond de plan : voiles dessinés en U ou en traits séparés (Villa Karima : 16 % de la surface de voile retrouvée), réservations dessinées avec les traits des poutres (Villa Karima, RDC de Villa Anfa), correction d'un élément à l'unité dans l'aperçu (aujourd'hui la correction passe par le rôle des calques, puis AutoCAD).
- Génération du plan de principe depuis la sortie ADAPT ; tracé des câbles (aucun plan d'exécution avec câbles reçu à ce jour).

- Tests d'intégration avec base de données, tests frontend.
- Application mobile React Native + Expo.
- Déploiement réel sur le VPS Contabo `progix.bacybrains.com`.
- Usage de Redis (enregistré, jamais utilisé).

## Bloquants

Aucun. Sur ce poste : pas de SDK .NET 8 ni de Python, le build et les tests backend passent par Docker (voir CLAUDE.md).

## Écarts entre règles décidées et code

- Étude des dalles : trois points codés sans décision explicite, marqués « à confirmer » dans BUSINESS_RULES.md (dépôt des pièces ouvert aux responsables, réouverture par les responsables, aucune pièce exigée pour clôturer).

## Bugs connus et incohérences mineures

- `deploiement/env.production.exemple` annonce un mot de passe avec symbole, mais Identity a `RequireNonAlphanumeric = false` (décision demandée, NEXT_STEPS 3).
- Créer une nouvelle version d'un devis validé le passe à « Remplacé » : le projet n'a plus de devis validé (facturation refusée, commandé à 0) jusqu'à la validation de la nouvelle version. Comportement existant, décision demandée.
- Le rappel de paiement avant injection reste calculé sur les factures émises.
- En développement, le service worker sert d'anciens fichiers JavaScript après une modification (Ctrl+Maj+R nécessaire). Sans effet en production (fichiers versionnés).
- Avis npm restant : PostCSS 8.4.31 embarqué par Next.js 15 (correction en Next 16).
- `appsettings.json` : `AllowedHosts: "*"` et secrets de développement. Sauvegardes gardées sur le serveur. Metabase en `latest`. Clés DataProtection non persistées hors du conteneur.

## Corrections de recette du 2026-11-24 (non commitées)
- Ancrages : 1 par tendon. Dalle supprimable malgré un devis non validé (ligne retirée). Même fichier ADAPT applicable à plusieurs dalles.
- Vérifié : 400 tests, lint, build web, suppression de dalle via l'API. Dépôt multi-dalles testé jusqu'au stockage MinIO (absent en local) : essai complet à refaire avec `docker compose up`.
- Hypothèse à valider : un devis envoyé ou expiré repasse en brouillon quand on en retire une dalle.
- Non faits, à valider avec le chef de projet : ratio passif moyen par dalle (point 6), condition polystyrène (point 7). La commande usine est passée à 1 ancrage par tendon le 2026-12-03.

## Retours de la recette des ingénieurs, 2026-11-27 (non commités)
- Suppression d'un projet non avancé par un ingénieur ; dalle à zéro absente du PDF du devis ; ratio passif moyen par dalle (migration `RatioPassifParDalle` du module Devis).
- Vérifié : 406 tests, lint, build web, essai API (PDF, suppression acceptée et refusée), capture de l'écran du devis.
- Mise en tension du 2026-11-27 : contrôle du groupe à 0,95 à 1,10 en attente de confirmation du responsable des chantiers.
