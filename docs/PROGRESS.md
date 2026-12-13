# Avancement de PROGIX

**Dernière mise à jour** : 2026-12-12, branche `refonte-interface` (dernier commit `110ce50`, tout commité et poussé). Environnement de test installé sur https://progixx.bacybrains.com le même jour.

Remplace les versions antérieures de ce fichier (dernière : 2026-11-24). Les anciens suivis `TODO.md` et `docs/AVANCEMENT.md` (2026-10-06) restent comme historique.

## Base de référence (vérifiée le 2026-12-12)

- Backend : `dotnet test backend/Progix.sln` : **647 réussis, 0 échec**.
- Web : `tsc`, `npm run lint` et `npm run build` propres.
- Scénarios réels joués sur l'API locale ; captures d'écran des tableaux de bord filtrés et de la liste des devis.
- Modules backend : Identity, Partenaires, Projets, Devis, Fichiers, Facturation et **Négoce** (réintégré le 2026-12-12).
- Tests d'intégration avec base, tests frontend, application mobile : absents.

## Déploiement (constaté le 2026-12-12)

- **Production** (`progix.bacybrains.com`, `/opt/apps/progix`) : toujours au commit `4a459d0` (2026-12-09, branche `main`). Elle n'a pas encore reçu la refonte : toutes les migrations listées dans NEXT_STEPS (étape 1) restent à appliquer.
- **Environnement de test** (`progixx.bacybrains.com`) : installé le 2026-12-12 sur le même VPS, pile Docker séparée (projet « progix-test », `/opt/apps/progix-test`, branche `refonte-interface`, `docker-compose.test.yml`, secrets dans `.env.test` non suivi). Web sur le réseau `progix_default` (alias `progix-test-web`), bloc `progixx.bacybrains.com` ajouté au Caddy de la production. Sauvegarde de la base de production faite avant l'installation (`/opt/apps/progix/backups/`). Détails et commandes : DEPLOIEMENT.md.
- Données de démonstration chargées sur le test : 30 comptes, 20 fonctions, 16 projets sur les 7 activités, négoce, production, services avec un bon d'intervention, pré-exécution, régions, compte `admin.becomar` limité à BECOMAR. Mot de passe des comptes : `ADMIN_PASSWORD` de `.env.test`.
- Aucun SMTP configuré, ni en production ni en test : aucun courriel ne part.
- **Accès temporaire à retirer** : la clé SSH « claude-progix-test », ajoutée dans `/root/.ssh/authorized_keys` du serveur pour l'installation, est à supprimer dès qu'elle ne sert plus.

## Terminé

### Session du 2026-12-12 (commitée et poussée)

| Lot | Contenu |
|---|---|
| Lot 4 BECOMAR, étapes 3 à 5 (dalles alvéolées, plancher réticulé, charpente béton) | Devis à prix au m² libre par zone. Fabrication des zones par les lots de production conformes (quantité prévue par zone, essai refusé sur un lot rattaché). Livraison : sortie du stock BBR, cession automatique au prix de vente BBR si le projet est APT. Pose par le chef de chantier (il ne voit que ses zones), procès-verbal de fin de pose, contrat et facture. |
| Lot 5 services (renforcement, réparation, inspection), étapes 1 à 3 | Activités de service, fonction Technicien, équipe du projet, partenaires sous-traitants BBR et Aquila, date prévue par zone, page Interventions. Devis par unité (m², forfait, ml, u, h). Remise finale au m², en pourcentage ou en montant. Bon d'intervention BI numéroté par entité et par an, sans stock, facturable. |
| Transversal | Compte limité à une société (Paramétrage > Utilisateurs). Filtres société et activité sur l'accueil, le tableau de la direction, les statistiques des paiements, les listes des projets et des devis. |
| Contrôle de société durci | Pièce ou fichier de l'autre société ouvert par identifiant : 404. Création ou action sur l'autre société : 403 au message unique (helper `RefusEntite`). Production visible à qui a le droit de production ; synthèse client complète ; fichiers qui suivent la société de leur rattachement. |
| Règle de travail | Répartition des modèles inscrite dans CLAUDE.md (Sonnet 5.5 simple, Opus 5.5 compliqué, Fable 5.2 pour un avis). |

### Du 2026-12-09 au 2026-12-12 (commité)

| Lot | Contenu |
|---|---|
| Adaptation au téléphone (12-09) | Lots 1 à 4 : navigation en bas, Chantier, suivi, fiches de tension et d'injection, toutes les listes en cartes ; polices IBM Plex gardées dans le dépôt. |
| Refonte de l'interface (12-11) | Lots A, B, C : navigation à deux niveaux, fiche projet en sections, pages de travail en colonnes ou liste, module Pré-exécution (import ADAPT PTTotal et RebarTotal). |
| Fonctions dynamiques (12-11 et 12-12) | Étapes 1 à 4 : droits par fonctionnalité contrôlés par l'API et l'écran, écran « Fonctions et droits ». Plus aucun code de rôle lu par les écrans. |
| Lot 1 BECOMAR (12-12) | Négoce réintégré, stock par entité, prix de vente par entité. |
| Tendons dans le stock (12-12) | Étapes 1 à 3 : articles de post-tension au catalogue, la logistique consomme le stock unique, reprise de l'ancien stock avec coût unitaire obligatoire. |
| Lot 2 BECOMAR (12-12) | Fiches « société du groupe », bon de livraison et facture de cession de BECOMAR à AFRICA PT. |
| Lot 3 BECOMAR (12-12) | Production de l'usine (déclarations, lots, taux de rebut) et essais du laboratoire. |

### Du 2026-11-22 au 2026-12-03 (commité)

- 11-22 : plusieurs commandes usine par dalle, import des plans de câblage DXF, forfait fixe par type de construction, variantes et relecture des devis, suivi de contrat, tableau de bord élargi, menu en accordéon.
- 11-24 à 11-30 : corrections de recette (ancrages à 1 par tendon, dalle retirée d'un devis non validé), bornes de la fiche de tension 0,95 à 1,10 Ao, suppression de projet par un ingénieur, dalle à zéro, ratio passif par dalle, dossiers du devis (offre et phase devis).
- 12-01 à 12-03 : entité et extraction de dalles, étage commun, ajout rapide de personnes, plans DXF en courbes, fiche 360° du client, chèques retournés impayés, accessoires hors catalogue, actualisation automatique des écrans (SSE), régions de chantier et chef de région.

### Avant le 2026-11-22

Voir `git log` et BUSINESS_RULES.md : six modules d'origine, devis en trois étapes, étude, exécution, chantier, évaluation des dessinateurs, notifications, habilitations, paiements par dalle, imports ADAPT et Excel.

## En cours / à reprendre

- Aucun chantier de code ouvert : la session du 2026-12-12 est entièrement commitée.
- À essayer par le métier (jamais essayé hors données de démonstration) : lots 1 à 5 BECOMAR, fonctions dynamiques, refonte de l'interface, adaptation au téléphone, reprise du stock de la logistique, cession entre sociétés, bon d'intervention.
- Reprise du stock : à essayer d'abord sur une copie de la base avant tout envoi au chantier en production.

## Pas commencé

- Lot 3 version 2 : ordres de fabrication planifiés, nomenclatures et consommation des matières, coût de revient calculé.
- Fond de plan : voiles en U ou en traits séparés, réservations dessinées avec les traits des poutres, correction d'un élément à l'unité ; génération du plan de principe ; tracé des câbles.
- Tests d'intégration avec base, tests frontend.
- Application mobile React Native + Expo (périmètre à définir).
- Usage de Redis (enregistré, jamais utilisé : l'utiliser ou le retirer).
- Accroch' ne lit pas PROGIX pour l'instant (décidé).

## Bloquants

- Aucun bloquant technique. Sur ce poste : pas de SDK .NET 8 ni de Python, build et tests backend par Docker (voir CLAUDE.md).
- Listes du métier manquantes : étapes des activités (dalles alvéolées, plancher réticulé, charpente, services) et types d'essais du laboratoire (voir « Hypothèses à faire confirmer »).

## Hypothèses à faire confirmer (codées sans décision du métier)

| Sujet | Hypothèse codée | Source |
|---|---|---|
| Étapes des activités | Étude, validation BCT, plans d'exécution, fabrication, livraison, pose, identiques pour les trois activités ; services : diagnostic, étude, intervention, procès-verbal ; inspection : visite, rapport. Inventées, réglables. | BUSINESS_RULES §4 (lots 4 et 5) |
| Essais du laboratoire | Liste de départ inventée (compression 7 et 28 jours, flexion, écart de longueur, absorption, aspect) avec bornes indicatives. | BUSINESS_RULES §14, « inventé 2026-12-12 » |
| Numéro de lot | Format code article, AAMMJJ, rang du jour. | BUSINESS_RULES §14 |
| Contrat des autres activités | Sans missions, charges du client, délais ni réceptions de la post-tension (choix de codage, à relire). | BUSINESS_RULES §4, lot 4 étape 5 |
| Remise des devis par unité | La remise au m² ne porte que sur les lignes au m². | BUSINESS_RULES §4, lot 5 étape 2 |
| Reprise du stock par entité | Mouvement sans pièce vers Africa PT ; ancien coût moyen dans les deux entités. | BUSINESS_RULES §14 |
| Négoce | Préfixes CMD et ACH ; coût de revient facultatif à l'entrée Production ; coût moyen des articles produits saisi par la fonctionnalité `negoce_prix_achat` ; indicateurs de ventes directes ; grille de droits d'origine du gestionnaire de stock ; règles non tranchées (sortie refusée au-delà du stock, réception plafonnée, avoir sans retour en stock...) ; devis signé non modifiable. | BUSINESS_RULES §14 |
| Devis | Relecteur qui valide son propre brouillon ; refus qui laisse le brouillon modifiable ; variante validée sur projet lancé qui remplace le devis (état Remplacé) ; dalle retirée d'un devis envoyé ou expiré qui le repasse en brouillon. | BUSINESS_RULES §1 et §8 |
| Contrat | Retour arrière d'un niveau de suivi réservé à certains rôles. | BUSINESS_RULES §9 |
| Étude et exécution | Dépôt et réouverture des études ; qui ouvre un dossier d'exécution et ce qu'il faut pour le terminer. | BUSINESS_RULES §5 |
| Tension | Groupe de câbles entre 0,95 et 1,10 fois la somme des Ao (la fiche papier ne donne pas de borne de groupe). | BUSINESS_RULES §6 |
| Fichiers par dalle | Dépôt ouvert à tous les rôles. | BUSINESS_RULES §12 |

## Écarts entre règles décidées et code

- BUSINESS_RULES §14 : la ligne « Accessoires de post-tension : pas intégrés au catalogue d'articles, à confirmer, non fait » est périmée depuis le lot « Tendons dans le stock » (accessoires, toron, gaines et ancrages sont au catalogue). À corriger dans BUSINESS_RULES lors d'une prochaine session.
- CLAUDE.md : cite six modules (le Négoce est le septième), des contrôles par `Roles.*` et politiques (l'API passe par les fonctionnalités depuis le 2026-12-11) et « Redis non utilisé ». Fichier non modifié par le handoff : à proposer.
- Rien d'autre de connu : le code suit les règles décidées. Aucun écart tranché seul pendant cette session.

## Bugs connus et incohérences mineures

- En local, tous les fichiers répondent 500 après un redémarrage : le S3 local (moto) garde les fichiers en mémoire et les perd. Sur une base neuve, les 159 fichiers de démonstration répondent 200. Ce n'est pas un bug de l'application.
- Créer une nouvelle version d'un devis validé le passe à « Remplacé » : le projet n'a plus de devis validé (facturation refusée, commandé à 0) jusqu'à la validation de la nouvelle. Comportement existant, décision demandée.
- Le rappel de paiement avant injection reste calculé sur les factures émises.
- `deploiement/env.production.exemple` annonce un mot de passe avec symbole, mais Identity a `RequireNonAlphanumeric = false` (fichier de production, à corriger sur demande).
- La reprise des parts de facture relit toutes les factures à chaque démarrage tant qu'une facture d'acompte n'a pas retrouvé son devis validé : à alléger si le volume grandit.
- Neuf tendons voisins ont une longueur inversée côté DXF (association étiquette et câble ambiguë entre câbles parallèles proches) : le PTTotal fait foi.
- En développement, le service worker peut servir d'anciens fichiers JavaScript (Ctrl+Maj+R).
- Avis npm restant : PostCSS 8.4.31 embarqué par Next.js 15 (correction en Next 16).
- `appsettings.json` : `AllowedHosts: "*"` et secrets de développement ; sauvegardes gardées sur le serveur ; Metabase en `latest` ; clés DataProtection non persistées hors du conteneur.
- Bus d'événements des écrans en mémoire : une seule instance de l'API possible.
