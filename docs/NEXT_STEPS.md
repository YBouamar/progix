# Prochaines étapes

**Dernière mise à jour** : 2026-12-14

Par ordre de priorité. Chaque étape doit pouvoir démarrer une session. Retirer une étape terminée lors du `/handoff`. Répartition des modèles pour déléguer : voir CLAUDE.md.

## 1. Terminer le module Commercial sur le test

Contexte : le module Commercial (fusion d'Accroch') est codé, déployé sur https://progixx.bacybrains.com (commit `f285a0c`), recetté et contre-recetté (124 OK sur 128, `docs/recette/RECETTE_COMMERCIAL_2026-12-14.md`).

Reste à faire :
- **Colonne « Devis signé »** de la liste des affaires (AN-08) : finir la correction, `npm run build` et `npm run lint`, commit, redéploiement sur progixx (procédure DEPLOIEMENT.md, section « Environnement de test », sans relancer le script de démonstration), vérification à 1 400 px et 1 280 px. Commiter en même temps `docs/DECISIONS.md` et `docs/recette/RECETTE_COMMERCIAL_2026-12-14.md` (décision E18).
- **Cahier de recette commercial** (`docs/recette/CAHIER_RECETTE_COMMERCIAL.md`) : corriger les attendus C09, C18, D18, E15, E18, B17 selon la section « Attendus du cahier à revoir » du rapport du 2026-12-14.
- **A16** : jouer à la main sur le test les deux étapes non jouées (réordonner les régions, tenter de supprimer une région utilisée), puis rétablir l'ordre d'origine.
- **F19** : après la photo automatique du lundi 5 h UTC, vérifier à l'écran que la photo du jour s'affiche figée.
- **Règles « [à confirmer] » de BUSINESS_RULES.md §15** (environ dix lignes : statuts d'affaire, attribution du CA, région d'une vente, commerciaux suivis, carnet, impayés, droits du secrétariat) : les poser à Yassine en questions fermées, puis reporter les réponses dans BUSINESS_RULES.md et DECISIONS.md.

Critère de fin : correction déployée et vérifiée, cahier corrigé, A16 et F19 joués, plus aucune ligne « [à confirmer] » sans réponse dans BUSINESS_RULES.md §15.

## 2. Faire essayer la refonte et le module Commercial par le métier, puis les mettre en production

Contexte : l'environnement de test est installé depuis le 2026-12-12 ; la production est toujours au commit `4a459d0` (2026-12-09, branche `main`) et n'a reçu ni la refonte ni le module Commercial.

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
| Négoce (nouveau schéma) | `Negoce`, `NegoceSignatureEtVerrouStock` (11-22), puis `StockParEntite`, `PrixVenteParEntite`, `CodeLogistiqueArticles`, `FournisseurSocieteGroupe`, `CessionGroupe`, `FactureCession`, `ProductionUsine`, `EssaisLaboratoire` (12-12), `RetourImpayeVente` (12-13) |
| Commercial (nouveau schéma) | `Commercial`, `NomsValidateursEtDoublonProspect` (12-13) |

La production étant au commit `4a459d0`, vérifier dans `__EFMigrationsHistory` ce qui est déjà appliqué. Les migrations datées 11-11 et 11-12 (`ExportsAdaptConserves`, `PresenceUtilisateurs`, `ParametresEvaluation`) sont censées être déjà en production ; `ForfaitPropreEtMezzanine` et `RatioPassifSaisi` (11-14) aussi si la mise en ligne du 2026-11-15 est avérée : à contrôler dans `__EFMigrationsHistory`. Fichiers : `backend/src/Modules/*/Infrastructure/Migrations/` (le module Négoce a le même dossier).

Après le déploiement :
- **Reprise de l'ancien stock de la logistique** (onglet « État de stock », par le directeur, coût unitaire obligatoire par article) : l'essayer d'abord sur une copie de la base, puis la faire avant tout envoi de commande usine au chantier (PROPOSITION_STOCK_TENDONS.md).
- Créer les comptes et fonctions nécessaires dans « Fonctions et droits » (dont les fonctions commerciales : technico-commercial, directeur et manager commercial, comptabilité client, secrétariat commercial), régler la société de chaque compte (Paramétrage > Utilisateurs).
- Module Commercial : régler régions, équipe, listes, délais et services des réclamations, objectifs ; importer le CA historique par client (D9) dès que le métier fournit le fichier ; arrêter Accroch' (lot 19, D19) seulement sur demande explicite.
- Faire essayer par le métier, avec des données réelles, et noter les écarts dans PROGRESS.md : refonte de l'interface et téléphone, devis en trois étapes avec un vrai PTTotal et RebarTotal, pré-exécution, commandes usine multiples et import DXF, négoce et cession entre sociétés, production et essais, projets hors post-tension et services (devis, fabrication, bon de livraison ou d'intervention, pose, facture), filtres par société et activité.

Critère de fin : production sur le dernier commit, `/api/health` OK (Commercial listé), toutes les migrations appliquées, reprise du stock faite, un projet de chaque activité et une affaire commerciale parcourus de bout en bout par le métier, retours consignés.

## 3. Décisions à prendre (aucun code avant réponse)

- Devis : nouvelle version d'un devis validé, garder l'ancienne comme référence de prix et de « commandé » jusqu'à la validation de la nouvelle ?
- Boutons de gestion des listes liées au projet (catégories de dépense, accessoires) ; commercial créé par le bouton sans mot de passe connu : envoi d'invitation par courriel ?
- Mot de passe encore demandé pour saisir un paiement, retiré des signatures : le garder ?
- Évaluation des dessinateurs : le dessinateur en chef règle-t-il les seuils ? Chiffre du menu Devis d'un ingénieur : brouillons seulement ? Projet dont le seul devis est rejeté : relisté dans « À créer » ? Ratio actif à zéro : signalement ou blocage ?
- Politique de mot de passe : corriger `deploiement/env.production.exemple` (fichier de production, sur demande).
- Redis : l'utiliser ou le retirer de la stack ?
- Grille des forfaits : valeurs réelles des tranches. Le responsable administratif modifie la grille mais n'a pas la page Paramétrage dans son menu.
- Réclamations : rendre obligatoire la précision de la nature « Autre » (laissée facultative le 2026-12-14, point à reprendre).
- Refus d'un plafond de crédit : demander un motif ?
- Format du numéro de lot de production (HOU-16-261211-1) : l'usine en a-t-elle un ? (les listes de départ des étapes et des essais sont confirmées depuis le 2026-12-13 et restent réglables)

## 4. Serveur de production

- Sauvegarde de nuit : vérifier par `crontab -l` la ligne `0 2 * * * /opt/apps/progix/deploiement/sauvegarde.sh >> /var/log/progix-sauvegarde.log 2>&1` ; copie hors serveur.
- `git stash drop` (réglages locaux repris dans le dépôt), dossier `backups/` non suivi à ranger.
- Clés DataProtection à conserver hors du conteneur (avertissement au démarrage de l'API).
- Mises à jour Ubuntu en attente, clé SSH à la place du mot de passe root.
- Bus d'événements en mémoire : une seule instance de l'API.

## 5. Application mobile React Native + Expo

Définir d'abord le périmètre (rôles chantier ? saisie hors ligne ?) et l'authentification (le cookie HttpOnly convient mal au mobile). L'adaptation au téléphone de l'application web (2026-12-09) couvre déjà une partie du besoin : décider si elle suffit. Aucune ligne de code avant décision.

## Plus tard

- Lot 3 version 2 (ordres de fabrication planifiés, nomenclatures, coût de revient calculé).
- Fond de plan : voiles en U ou en traits séparés, réservations, correction d'un élément à l'unité ; plan de principe depuis la sortie ADAPT ; tracé des câbles.
- Passage à Next.js 16 (avis PostCSS), tests frontend, formule poutre, tableaux de commande, de mise en tension et d'injection, PDF et pièces jointes hors ligne, suppression de `TODO.md` et `docs/AVANCEMENT.md` après accord, notifications push application fermée (clé VAPID, abonnements).
- Corriger la ligne périmée de BUSINESS_RULES §14 sur les accessoires de post-tension.
- Tests d'intégration : « tout ou rien » de la reprise du stock et rattachement des commandes envoyées.
