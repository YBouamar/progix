# Avancement de PROGIX

**Dernière mise à jour** : 2026-12-24 (mes tâches, retours du 24 décembre et messagerie, section suivante) ; 2026-12-23 (planning et informations client, section suivante) ; 2026-12-14, branche `refonte-interface` (dernier commit poussé : ce handoff, après `167db42` ; reste la correction d'affichage de la colonne « Devis signé » en cours par un agent au moment du handoff).

Remplace la version du 2026-12-12. Les anciens suivis `TODO.md` et `docs/AVANCEMENT.md` (2026-10-06) restent comme historique.

## Mes tâches, retours du 24 décembre et messagerie, report sur la refonte (2026-12-24, branche `refonte-bct`, non poussée, non déployée)

- Fait : les trois ensembles de production (commits fea439c à 4af13c1), avec les demandes de devis, les autres activités et les comptes limités à une société. Règles et points « À confirmer » : BUSINESS_RULES.md, sections 1, 4, 5, 17 et 18.
- Migrations : `Initial` (Taches et Messagerie, tables nouvelles), `PlansValidesAvantEnvoi` (Projets, remplace les trois de production). Catalogue des droits en version 18 : `planning_ingenieurs`, `fichiers_dalles_validation`, `plans_validation`.
- À la mise en service : une dalle de post-tension déjà engagée est « validée (repris) » ; les fichiers des autres restent à valider par l'ingénieur ; toute dalle pas encore envoyée au bureau de contrôle attend la validation de l'ingénieur d'exécution, à affecter s'il manque.
- Corrigé au passage : les avis d'affectation passaient d'une société à l'autre ; la création d'une dalle ou d'une zone annonçait des plans à faire avant que ses fichiers soient validés ; le planning défilait après une date changée sur la ligne (défaut présent aussi en production).
- Vérifié : 1169 tests unitaires et 276 d'intégration réussis, 0 échec ; types, lint et build web ; parcours dans Chromium à 1440 et 390 px, avec un stockage de fichiers simulé.
- Non vérifié : vrais téléphones, Safari et Firefox, vrai stockage MinIO, données de progixx, notification du navigateur (bloquée dans l'essai).
- À savoir : une fonction créée à la main et déjà réglée ne reçoit pas d'office les nouveaux droits.

## Planning des demandes, import Word et lien client, report sur la refonte (2026-12-23, branche `refonte-bct`, non poussée, non déployée)

- Fait : les trois fonctions de production (commits 312ff22 à 2910e47), avec les demandes de devis dans le planning. Règles et points « À confirmer » : BUSINESS_RULES.md, sections 3, 4 et 15 ; conception : `docs/superpowers/specs/2026-12-23-report-refonte-design.md`.
- Migrations : `PlanningDemandes` et `PlanningDemandesDevis` (Projets), `CodeDemandeDevisParSociete` (Commercial), `InformationsClient` (Partenaires). Catalogue des droits en version 17. Au premier démarrage, les demandes de devis en attente entrent au planning.
- Corrigé au passage : la première demande de devis de la seconde société échouait (code unique pour les deux sociétés) ; deux validations simultanées créaient deux projets ; civilité devinée « M. » à l'enregistrement d'une fiche.
- Vérifié : 1129 tests unitaires et 227 d'intégration réussis ; types, lint et build web ; 59 essais d'attaque sur la pile locale (Caddy avec le fichier de production, web construit, API en mode Production) ; parcours à 1440 et 390 px dans Chromium, avec un stockage de fichiers simulé.
- Non vérifié : vrai stockage MinIO, données de progixx, vrais téléphones, Safari et Firefox, site en HTTPS derrière le serveur réel.
- À savoir : une fonction créée à la main et déjà réglée ne reçoit pas d'office les nouveaux droits.

## Circuit du bureau de contrôle et droits du directeur, report sur la refonte (2026-12-22, branche `refonte-bct`, non poussée, non déployée)

- Fait : mêmes règles qu'en production (voir BUSINESS_RULES.md), avec le droit `bordereau_bct`, le contrôle de société et la colonne « À envoyer au BCT ». Les autres activités gardent leur étape de contrôle propre. Répartition Exécution / Chantier des autres activités confirmée par Yassine.
- Migration : `EnvoisBureauControle` (Projets), avec reprise des dates d'envoi des projets de post-tension. Catalogue des droits en version 16 (bordereau au bureau de contrôle, messages supprimés, avis des messages).
- Vérifié : 1035 tests unitaires et 187 tests d'intégration passés ; types, lint et build web ; données de démonstration chargées jusqu'au bout ; parcours complet dans le navigateur (refus, second envoi, validation, deux dalles sur un bordereau, projet de dalles alvéolées) à 1440 et 390 px, avec un stockage de fichiers simulé.
- Non vérifié : vrai stockage MinIO, données de progixx, vrais téléphones.
- À savoir : une fonction créée à la main qui établissait des bordereaux BCT doit recevoir le nouveau droit dans « Fonctions et droits ».

## Fiche projet réorganisée, report sur la refonte (2026-12-22, branche `refonte-fiche-projet`, non poussée, non déployée)

- Fait : report des commits de production 4391030 à 5a45280. Onglets par métier, messagerie flottante en direct, remarques de dalle à trois niveaux, proposition de contrat puis d'ingénieur d'exécution, bordereau BCT ouvert aux dessinateurs, surfaces ADAPT arrondies au m², fin de la comparaison devis / commande usine, « Mes dalles » avec projet et niveau. Règles et points « À confirmer » : BUSINESS_RULES.md, sections 4, 5 et 8.
- Propre à la refonte : droits par `Droits.*` (action `remarques_dalles`, version 13), refus d'un compte d'une autre société, autres activités (Zones, Exécution, Chantier selon leurs étapes, pas de pré-exécution).
- Migrations : `20261222180216_FermetureEcartsCommandeUsine` (Devis), `20261222180706_MessagerieEtRemarquesDalles` (Projets). Au premier démarrage, les projets qui ont un contrat non annulé passent En réalisation.
- Vérifié : 1026 tests unitaires et 180 tests d'intégration réussis, 0 échec ; types, lint et build web ; parcours dans le navigateur sur une base à part, à 1440 et 390 px, avec un stockage de fichiers simulé.
- Non vérifié : vrai stockage MinIO, vraies données, passage derrière Nginx Proxy Manager, vrais téléphones ; contrat d'une autre activité et passage de ses zones jusqu'à la pose, vus par les tests et non à l'écran.
- Constats antérieurs, non traités : les étapes des zones ne changent pas le statut du projet (jamais Terminé) ; les avis d'étapes de la cloche traitent encore les zones comme des dalles à 11 étapes ; une fonction créée à la main ne reçoit pas d'office le nouveau droit.

## Base de référence (vérifiée le 2026-12-14)

- Backend : `dotnet test backend/Progix.sln` : **876 tests unitaires et 113 tests d'intégration réussis, 0 échec**, build sans avertissement (après le commit `f285a0c`).
- Web : `tsc`, `npm run lint` et `npm run build` propres (après `f285a0c`).
- Modules backend : Identity, Partenaires, Projets, Devis, Fichiers, Facturation, Négoce et **Commercial** (nouveau, schéma `commercial`, 24 tables).
- Deux recettes complètes jouées sur l'environnement de test par des agents, avec captures d'écran :
  - recette globale du 2026-12-13 (`docs/recette/RECETTE_GLOBALE_2026-12-13.md` et `.xlsx`, 140 cas), anomalies corrigées par le commit `3e8eaf4` ;
  - recette du module commercial du 2026-12-14 (`docs/recette/RECETTE_COMMERCIAL_2026-12-14.md` et `.xlsx`, 128 cas) : 113 OK avant correction, **124 OK après correction**, 3 KO dus au cahier, 1 bloqué.
- Tests frontend et application mobile : absents.

## Déploiement (constaté le 2026-12-14)

- **Production** (`progix.bacybrains.com`, `/opt/apps/progix`) : non touchée pendant la session, toujours au commit `4a459d0` (2026-12-09, branche `main`). Elle n'a reçu ni la refonte ni le module Commercial.
- **Environnement de test** (`progixx.bacybrains.com`, `/opt/apps/progix-test`, projet Docker « progix-test ») : au commit `f285a0c`. La correction de la colonne « Devis signé » n'y est pas encore.
  - Migrations du module Commercial appliquées (`20261213202630_Commercial`, `20261213220315_NomsValidateursEtDoublonProspect`), plus `20261213205355_RetourImpayeVente` (Négoce).
  - Données de démonstration commerciales chargées : 32 prospects, 23 affaires, réclamations, ouvertures de compte, objectifs, CA historique. S'y ajoutent les données « RECETTE A » à « RECETTE R » créées par la recette.
  - Sauvegardes prises dans `/opt/apps/progix-test/` : `sauvegarde-avant-commercial-20261214-0024.dump` et `sauvegarde-avant-recette-20261214-0129.dump`.
  - Script de relance des données commerciales : `/opt/apps/progix-test/.demo-commercial.sh`, non suivi.
  - Première photo de la balance âgée prise le 2026-12-13 avec l'outil `scripts/declencher-tache` (méthode dans DEPLOIEMENT.md).
- Le script de démonstration passe par l'URL publique HTTPS (`API_URL: ${PUBLIC_URL}`), sinon le cookie Secure n'est pas renvoyé. `DEMO_PSQL` est facultatif.
- Aucun SMTP configuré, ni en production ni en test.
- **Accès temporaire à retirer** : la clé SSH « claude-progix-test » de `/root/.ssh/authorized_keys` a encore servi pendant cette session ; à supprimer dès qu'elle ne sert plus.

## Terminé

### Nouveau design des PDF (2026-12-14, soir)

- Tous les PDF émis refaits d'après la maquette validée (facture, avoir, devis et conditions d'offre, bon de livraison et d'intervention, reçu de paiement et de remboursement, documents de vente directe, contrat, attestation, bordereaux, fiches de chantier, journal de trésorerie) : charte commune `backend/src/Modules/Progix.Modules.Facturation/Pdf/Charte.cs`, couleur du modèle de la société émettrice, police IBM Plex Sans embarquée (OFL).
- BECOMAR en Graphite par défaut, migration de données `BecomarGraphite` (seulement si BBR est encore en Bordeaux).
- Test `ChartePdfTests` : chaque type de PDF se génère pour chaque société ; avec `PROGIX_APERCUS_PDF=<dossier>`, les exemplaires y sont écrits pour relecture.
- Impressions ajoutées (même soir) : bon de commande client et fournisseur, ordres de fabrication (usine, commande usine, zone des autres activités), avec un bouton dans chaque écran ; lien de vérification retiré sous le QR ; ratio passif moyen confirmé dans les conditions de l'offre.
- Non déployé.

### Session du 2026-12-13 au 2026-12-14 (commitée et poussée)

| Sujet | Contenu |
|---|---|
| Recette globale du 2026-12-13 | Cahier de 140 cas joué par six agents, rapport global en md, en xlsx et en tableau partagé. Corrections du commit `3e8eaf4` :<br>- AN-01 : listes et filtres limités à la société du compte ;<br>- AN-02 : `GET /api/clients/recherche` ;<br>- AN-07 : messages de refus partout (`UseRefusAvecMessage`) ;<br>- montants au format français (`FormatFr.cs`) ;<br>- page Interventions : filtres période, technicien et projet, droit `interventions` (version 8 du catalogue), accès du responsable des chantiers ;<br>- reprise du stock refusée à un compte limité. |
| Module Commercial (fusion d'Accroch') | Redéveloppement complet dans `Progix.Modules.Commercial` et `web/src/app/(app)/commercial/**` :<br>- prospects, doublons et import du salon ;<br>- fiches et portefeuille ;<br>- affaires (AFF-NNNNN-AAAA) aux statuts automatiques ;<br>- ouvertures de compte, plafonds et validations ;<br>- réclamations (RCL-NNNNN-AAAA) avec délais, escalade et services ;<br>- objectifs et CA commercial HT ;<br>- carnet, balance âgée avec photo hebdomadaire, impayés et recouvrement ;<br>- synthèse commerciale, rapport hebdomadaire et paramètres. |
| Liens avec PROGIX | Contrats du SharedKernel : `IChiffreAffairesClients`, `ICreancesClients`, `ICarnetProjets`, `ICarnetVentes`, `IPiecesAffaire`, `ISuiviAffaires`, `IPartenairesEcriture`, etc. Commandes, factures, paiements, retours impayés et cessions (exclues) lus depuis les modules existants. |
| Fonctions et comptes | Fonctions technico-commercial (remplace agent commercial), directeur commercial, manager commercial, comptabilité client et secrétariat commercial. Version 9 du catalogue, droits `com_*`. Comptes de test dans le README. |
| Cahier de recette commercial | `docs/recette/CAHIER_RECETTE_COMMERCIAL.md`, 128 cas, validé par le CPT. |
| Recette commerciale du 2026-12-14 | Six parties jouées. Dix corrections dans le commit `f285a0c` :<br>- droits d'écran alignés sur l'API pour les fiches et les réclamations (`ACCES_PAR_API` dans `nav.ts`) ;<br>- `GET /api/commercial/reclamations/clients` ;<br>- tableaux en cartes lisibles sur téléphone ;<br>- photo de balance demandée par date ;<br>- intervenants de l'ouverture de compte toujours affichés ;<br>- montant négatif signalé ;<br>- fiche inaccessible signalée ;<br>- recherche des réclamations dans la description.<br>Contre-recette à l'écran : 11 KO levés. |
| Exploitation | Outil `scripts/declencher-tache` pour lancer une tâche Hangfire récurrente sur le test (`5d74c23`). |

### Session du 2026-12-12 (commitée)

Lots 4 et 5 BECOMAR (projets hors post-tension, services, bon d'intervention), compte limité à une société, filtres société et activité, contrôle de société durci, répartition des modèles dans CLAUDE.md.

### Du 2026-12-09 au 2026-12-12 (commité)

Adaptation au téléphone, refonte de l'interface (navigation, fiche projet en sections, pré-exécution), fonctions dynamiques, lots 1 à 3 BECOMAR (négoce, stock par entité, cession, production, laboratoire), tendons dans le stock unique.

### Avant le 2026-12-09

Voir `git log` et BUSINESS_RULES.md.

## En cours / à reprendre

- **Colonne « Devis signé »** (anomalie AN-08 de la recette commerciale) : elle sort du cadre à 1 400 px dans la liste des affaires.
  - Correction en cours par un agent (`web/src/app/(app)/commercial/affaires/[id]/page.tsx` modifié, non commité au moment du handoff).
  - Ensuite : build et lint, commit, redéploiement sur progixx, vérification à 1 400 px.
- **Cahier de recette commercial à revoir** (`docs/recette/CAHIER_RECETTE_COMMERCIAL.md`) pour les attendus contredits par une application conforme :
  - C09 : enchaînement avec C03, la règle ne fait jamais reculer d'office ;
  - C18 : le projet de démonstration est déjà lié ;
  - D18 : ordre de « Tout marquer comme lu » ;
  - E15 ;
  - E18 : précision de « Autre » facultative ;
  - B17 : message attendu.
- **A16** (régions : réordonner, supprimer une région utilisée de démonstration) : deux étapes non jouées. Elles modifient des données de démonstration partagées. À jouer à la main sur le test, puis à rétablir.
- **F19** : vérifier à l'écran la photo du jour après la photo automatique du lundi 5 h UTC.
- **Règles du module Commercial marquées « [à confirmer] »** dans BUSINESS_RULES.md §15 (interprétations faites au codage, une dizaine de lignes) : à faire confirmer par Yassine.
- À essayer par le métier, sur données réelles : tout le module Commercial, ainsi que les lots BECOMAR, les fonctions dynamiques, la refonte et le téléphone.

## Pas commencé

- **Lot 19 du module Commercial** : arrêt d'Accroch' (D19 : arrêt à la mise en service, lecture seule un mois, puis retrait). Seulement sur demande explicite.
- **Import réel du CA historique** par client (D9), une fois le fichier fourni par le métier.
- Lot 3 version 2 (ordres de fabrication, nomenclatures, coût de revient).
- Fond de plan : voiles, réservations, plan de principe, tracé des câbles.
- Tests frontend ; application mobile React Native + Expo (périmètre à définir).
- Usage de Redis (enregistré, jamais utilisé).

## Bloquants

- Aucun bloquant technique.
- Mise en production de la refonte et du module Commercial : décision de Yassine attendue sur la méthode (checkout de la branche ou fusion dans `main`), puis essai par le métier.

## Écarts entre règles décidées et code

- CLAUDE.md est en retard sur le code, et le handoff ne l'a pas modifié (proposition faite). Il cite :
  - six ou sept modules : Négoce et Commercial manquent dans la liste ;
  - un contrôle par `Roles.*` : l'API passe par les fonctionnalités ;
  - « tests d'intégration avec base absents » : il y en a 113.
- Réclamations : la nature « Autre » est acceptée sans précision. C'est conforme à la décision du 2026-12-14 (point à reprendre), mais le cahier de recette disait l'inverse.
- Aucun autre écart connu entre BUSINESS_RULES et le code.

## Bugs connus et incohérences mineures

- Colonne « Devis signé » hors cadre à 1 400 px (correction en cours, voir plus haut).
- Refus d'un plafond de crédit sans motif demandé (remarque de recette D13, pas de règle écrite).
- En local, les fichiers répondent 500 après redémarrage du S3 local (moto) : ce n'est pas un bug de l'application.
- Nouvelle version d'un devis validé : le projet n'a plus de devis validé jusqu'à la validation de la nouvelle (décision demandée).
- Le rappel de paiement avant injection reste calculé sur les factures émises.
- `deploiement/env.production.exemple` annonce un mot de passe avec symbole alors qu'Identity ne l'exige pas (fichier de production, sur demande).
- Reprise des parts de facture relue à chaque démarrage tant qu'un acompte n'a pas retrouvé son devis.
- Neuf tendons voisins à longueur inversée côté DXF (le PTTotal fait foi).
- Service worker en développement : Ctrl+Maj+R.
- Sous Playwright, sur la machine de travail des agents, les pages `(app)/.../[id]` donnent une ChunkLoadError : le proxy réencode les parenthèses. Ce n'est pas un bug de l'application ; le contournement est décrit dans le brief des testeurs.
- PostCSS 8.4.31 embarqué par Next.js 15.
- `appsettings.json` : `AllowedHosts: "*"` et secrets de développement ; Metabase en `latest` ; clés DataProtection non persistées ; bus d'événements en mémoire (une seule instance de l'API).
