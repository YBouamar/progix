# Prochaines étapes

**Dernière mise à jour** : 2026-12-12

Par ordre de priorité. Chaque étape doit pouvoir démarrer une session. Retirer une étape terminée lors du `/handoff`. Répartition des modèles pour déléguer : voir CLAUDE.md.

## 1. Faire essayer la refonte par le métier, puis la mettre en production

Contexte : l'environnement de test est **fait** (2026-12-12) : https://progixx.bacybrains.com, branche `refonte-interface`, données de démonstration chargées (procédure et commandes dans DEPLOIEMENT.md, section « Environnement de test »). La production est toujours au commit `4a459d0` (2026-12-09, branche `main`) et n'a pas reçu la refonte.

Reste à faire :
- Faire essayer le test par le métier et consigner les écarts dans PROGRESS.md (liste ci-dessous, « Après le déploiement »).
- Décision de Yassine : mettre la refonte en production par `git checkout refonte-interface` sur le serveur, ou par fusion dans `main` puis `git pull --ff-only`.
- Mise en production : sauvegarde (`deploiement/sauvegarde.sh`), la branche choisie, `docker compose -f docker-compose.prod.yml --env-file .env up -d --build`, migrations (appliquées au démarrage de l'API), contrôle des services et de `/api/health`. Ne pas toucher `.env`, `deploiement/` ni `docker-compose.prod.yml` sans demande explicite.
- **Reprise du stock** : l'essayer d'abord sur la copie (le test), avant de la faire en production.
- Retirer la clé SSH « claude-progix-test » de `/root/.ssh/authorized_keys` quand elle ne sert plus.

Migrations ajoutées depuis le 2026-11-12 (appliquées au démarrage de l'API, dans l'ordre de leur date) :

| Module | Migrations |
|---|---|
| Identity | `FonctionsDynamiques`, `VersionDroits`, `ReglageManuelFonctions` (2026-12-11), `EntiteUtilisateur` (2026-12-12) |
| Partenaires | `FichesSocieteGroupe` (2026-12-12) |
| Projets | `ForfaitPropreEtMezzanine` (11-14), `CommandesMultiples`, `ForfaitFixeTypeConstruction` (11-22), `RegionsChantier` (12-03), `AdaptPreExecution` (12-11), `ActivitesProjets`, `SuiviParZone`, `FabricationZones`, `ActivitesServices` (12-12) |
| Devis | `RatioPassifSaisi` (11-14), `VarianteDevis`, `RelectureDevis` (11-22), `RatioPassifParDalle` (11-27), `EtageCommun` (12-01), `PreExecution` (12-11), `DevisPrixLibre`, `LignesDevisUnites`, `RemiseDevisFormes` (12-12) |
| Facturation | `SuiviContrat` (11-22), `ChequeRetourneImpaye` (12-02), `LignesFactureUnite`, `BonsIntervention` (12-12) |
| Négoce (nouveau schéma) | `Negoce`, `NegoceSignatureEtVerrouStock` (11-22), puis `StockParEntite`, `PrixVenteParEntite`, `CodeLogistiqueArticles`, `FournisseurSocieteGroupe`, `CessionGroupe`, `FactureCession`, `ProductionUsine`, `EssaisLaboratoire` (12-12) |

La production étant au commit `4a459d0`, vérifier dans `__EFMigrationsHistory` ce qui est déjà appliqué. Les migrations datées 11-11 et 11-12 (`ExportsAdaptConserves`, `PresenceUtilisateurs`, `ParametresEvaluation`) sont censées être déjà en production ; `ForfaitPropreEtMezzanine` et `RatioPassifSaisi` (11-14) aussi si la mise en ligne du 2026-11-15 est avérée : à contrôler dans `__EFMigrationsHistory`. Fichiers : `backend/src/Modules/*/Infrastructure/Migrations/` (le module Négoce a le même dossier).

Après le déploiement :
- **Reprise de l'ancien stock de la logistique** (onglet « État de stock », par le directeur, coût unitaire obligatoire par article) : l'essayer d'abord sur une copie de la base, puis la faire avant tout envoi de commande usine au chantier (PROPOSITION_STOCK_TENDONS.md).
- Créer les comptes et fonctions nécessaires dans « Fonctions et droits », régler la société de chaque compte (Paramétrage > Utilisateurs).
- Faire essayer par le métier, avec des données réelles, et noter les écarts dans PROGRESS.md : refonte de l'interface et téléphone, devis en trois étapes avec un vrai PTTotal et RebarTotal, pré-exécution, commandes usine multiples et import DXF, négoce et cession entre sociétés, production et essais, projets hors post-tension et services (devis, fabrication, bon de livraison ou d'intervention, pose, facture), filtres par société et activité.

Critère de fin : production sur le dernier commit, `/api/health` OK, toutes les migrations appliquées, reprise du stock faite, un projet de chaque activité parcouru de bout en bout par le métier, retours consignés.

## 2. Remplacer les listes de départ inventées par celles du métier

- **Étapes des activités** (dalles alvéolées, plancher réticulé, charpente béton, renforcement, réparation, inspection) : aujourd'hui étude, validation BCT, plans d'exécution, fabrication, livraison, pose (services : diagnostic, étude, intervention, procès-verbal, bon d'intervention ; inspection : visite, rapport, bon d'intervention). Demander la vraie liste, les fonctions qui réalisent chaque étape et les documents exigés. Fichiers : `backend/src/Modules/Progix.Modules.Projets/Domain/Activite.cs` (liste de départ), écran `web/src/app/(app)/parametrage/activites.tsx` (Paramétrage > Activités et étapes). Une activité déjà portée par un projet se désactive, elle ne se supprime pas.
- **Types d'essais du laboratoire** : liste inventée (compression à 7 et 28 jours, flexion, écart de longueur, absorption d'eau, aspect), bornes indicatives. Demander à l'usine ses essais, unités, âges et bornes ; fichier de départ `backend/src/Modules/Progix.Modules.Negoce/Domain/Production.cs`, réglage dans l'écran Production, onglet « Types d'essais ».
- Format du numéro de lot (HOU-16-261211-1) : demander si l'usine en a un.

Critère de fin : listes validées par le métier saisies dans la configuration (ou la liste de départ remplacée dans le code si la production n'est pas encore initialisée), BUSINESS_RULES.md mis à jour (lignes « inventé » et « hypothèse » retirées).

## 3. Faire confirmer les hypothèses codées

Liste complète dans PROGRESS.md, « Hypothèses à faire confirmer ». À poser au métier sous forme de questions fermées, puis reporter la réponse dans BUSINESS_RULES.md et DECISIONS.md et corriger le code si besoin. Priorité : relecture des devis (relecteur qui valide son propre brouillon, refus), variante sur projet lancé, groupe de câbles en tension (0,95 à 1,10), contrat des autres activités (clauses), remise des lignes hors m², indicateurs de ventes directes, grille de droits du négoce.

Critère de fin : chaque ligne « [hypothèse] » ou « [à confirmer] » de BUSINESS_RULES.md a une réponse ou une date de relance.

## 4. Tests d'intégration avec base (en grande partie fait le 2026-12-13)

Projet `backend/tests/Progix.IntegrationTests` (17 tests sur une vraie base PostgreSQL, base unique créée puis supprimée ; ignorés sans la variable `PROGIX_TEST_PG`) : numérotation par entité et par an (FAC, BL, BI, PRD, CMD, ACH), plafond des espèces, contrôle de société, fonctions dynamiques, stock par entité et cession, réaffectation. Service PostgreSQL ajouté au job backend de `.github/workflows/ci.yml`.

Fait le 2026-12-13 : 17 tests, dont refus de modification de surface, situation financière et reprise du stock ; CI lancée aussi sur `refonte-interface`, verte, tests d'intégration exécutés. Reste éventuel : le « tout ou rien » de la reprise et le rattachement des commandes envoyées.

## 5. Décisions à prendre (aucun code avant réponse)

- Devis : nouvelle version d'un devis validé, garder l'ancienne comme référence de prix et de « commandé » jusqu'à la validation de la nouvelle ?
- Boutons de gestion des listes liées au projet (catégories de dépense, accessoires) ; commercial créé par le bouton sans mot de passe connu : envoi d'invitation par courriel ?
- Mot de passe encore demandé pour saisir un paiement, retiré des signatures : le garder ?
- Évaluation des dessinateurs : le dessinateur en chef règle-t-il les seuils ? Chiffre du menu Devis d'un ingénieur : brouillons seulement ? Projet dont le seul devis est rejeté : relisté dans « À créer » ? Ratio actif à zéro : signalement ou blocage ?
- Politique de mot de passe : corriger `deploiement/env.production.exemple` (fichier de production, sur demande).
- Redis : l'utiliser ou le retirer de la stack ?
- Grille des forfaits : valeurs réelles des tranches. Le responsable administratif modifie la grille mais n'a pas la page Paramétrage dans son menu.
- Accroch' : intégré à PROGIX comme module Commercial (décidé le 2026-12-13), lots dans `docs/PROPOSITION_COMMERCIAL.md`, section 6.

## 6. Serveur de production

- Sauvegarde de nuit : vérifier par `crontab -l` la ligne `0 2 * * * /opt/apps/progix/deploiement/sauvegarde.sh >> /var/log/progix-sauvegarde.log 2>&1` ; copie hors serveur.
- `git stash drop` (réglages locaux repris dans le dépôt), dossier `backups/` non suivi à ranger.
- Clés DataProtection à conserver hors du conteneur (avertissement au démarrage de l'API).
- Mises à jour Ubuntu en attente, clé SSH à la place du mot de passe root.
- Bus d'événements en mémoire : une seule instance de l'API.

## 7. Application mobile React Native + Expo

Définir d'abord le périmètre (rôles chantier ? saisie hors ligne ?) et l'authentification (le cookie HttpOnly convient mal au mobile). L'adaptation au téléphone de l'application web (2026-12-09) couvre déjà une partie du besoin : décider si elle suffit. Aucune ligne de code avant décision.

## Plus tard

- Lot 3 version 2 (ordres de fabrication planifiés, nomenclatures, coût de revient calculé).
- Fond de plan : voiles en U ou en traits séparés, réservations, correction d'un élément à l'unité ; plan de principe depuis la sortie ADAPT ; tracé des câbles.
- Passage à Next.js 16 (avis PostCSS), tests frontend, formule poutre, tableaux de commande, de mise en tension et d'injection, PDF et pièces jointes hors ligne, suppression de `TODO.md` et `docs/AVANCEMENT.md` après accord, notifications push application fermée (clé VAPID, abonnements).
- Corriger la ligne périmée de BUSINESS_RULES §14 sur les accessoires de post-tension et proposer la mise à jour de CLAUDE.md (septième module Négoce, contrôle des droits par fonctionnalités).
