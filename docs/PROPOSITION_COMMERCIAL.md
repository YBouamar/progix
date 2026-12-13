# Activité commerciale dans PROGIX : intégration d'Accroch'

Document de travail, version 2 du 2026-12-13, branche `refonte-interface`. La version 1 (même jour) a été relue par CPT Atlas (`docs/REVUE_CPT_COMMERCIAL.md`, verdict « Validé avec réserves », 7 réserves bloquantes) ; **Yassine a validé le 2026-12-13 toutes les recommandations D1 à D20** de cette revue. Cette version intègre les réserves, les corrections par section, les 20 décisions, l'ordre corrigé des lots et les règles de travail des lots parallèles.

**État** : le lot 0 (socle) est développé (section 6.3). Les autres lots sont à faire. Règles décidées : BUSINESS_RULES.md, section 15 ; décisions : DECISIONS.md, 2026-12-13.

## 0. Contexte et décision du client

- BECOMAR et AFRICA PT ont décidé le 2026-12-13 qu'**Accroch' disparaît en tant qu'application** : la gestion de l'activité commerciale devient un module de PROGIX, redéveloppé dans l'identité de PROGIX (pas la charte Accroch').
- Accroch' V1 faisait **saisir à part** le CA, la balance âgée, les règlements, les impayés et les montants commandés et livrés. Dans PROGIX, ces données sont **lues** dans les modules qui les produisent (Devis, Facturation, Négoce), par contrats. Plus aucune double saisie.
- Cette décision **remplace** celle du 2026-12-12 « Accroch' ne lit pas PROGIX pour l'instant » (DECISIONS.md, ligne barrée).
- **Écart voulu avec BUSINESS_RULES 10** (décision D1) : le CA de PROGIX se calcule en TTC et sépare post-tension et ventes directes. Le **CA commercial** du module est en HT net d'avoirs, les deux activités additionnées avec le détail par activité visible. Les deux chiffres portent des libellés différents : « CA commercial HT » (module Commercial) et « CA facturé TTC » (écrans financiers, inchangés).
- **Bascule et arrêt d'Accroch'** (décision D19) : arrêt le jour de la mise en service du module, lecture seule un mois, puis retrait (lot 19, configuration de déploiement touchée seulement sur demande explicite). Accroch' n'a pas servi en réel (décision D9) : aucune reprise de ses données.

## 1. Inventaire complet d'Accroch'

### 1.1 Entités (schéma Prisma)

| Entité | Champs principaux | Règles |
|---|---|---|
| `User` | email (identifiant), mot de passe bcrypt, prénom, nom, rôle (11 rôles), initiales, téléphone, actif, région | Un rôle par compte. La région sert aux prévisions de CA et se recopie sur les clients du commercial. |
| `Region` | nom, ordre | Régions commerciales (utilisateurs, clients, CA prévu). |
| `Concurrent` | nom (unique), ville | Créé à la volée à la clôture « ratée » d'une affaire. |
| `Prescripteur` | type (maître d'ouvrage, architecte, BET, bureau de contrôle), nom, ville, contact, téléphone, email | Unique par type et nom. Lié aux affaires (MO, architecte, BET, BCT). |
| `Client` (prospect ou client) | code client (unique, attribué à l'ouverture), raison sociale, statut (prospect, client), statut prospect (nouveau, à qualifier, qualifié, abandonné), source (8 valeurs), détail de la source, segment (négociant, BTP, BPE, préfabricant, promoteur, particulier, autres), ville, zone, adresse, contact (nom, fonction, téléphone, email), produits d'intérêt (15 produits), identité légale (RC, IF, patente, forme juridique, capital, représentant légal, objet social, banque), conditions (code tarifaire, mode et délai de paiement, plafond de crédit et sa modalité, assurance crédit), commercial, région, référence d'import, date de passage client | Doublon refusé sur la raison sociale (sans casse). Pas d'ICE. |
| `Affaire` | code `AFF-AAAA-NNNN`, projet, type de projet, ville, adresse, surface, CA estimé, produits, source, statut, date d'appel d'offres, date de début de livraison, observations marché, client, commercial, prescripteurs (MO, architecte, BET, BCT), décideur (nom, fonction, téléphone, email), étude et offre (plans archi et BA reçus avec format, optimisation, étude comparative, étude parasismique, plan de pose, prise de cotes, unité du devis ml ou m², technicien d'étude, début d'étude, date d'offre), prochaine action et sa date, résultat (date d'accroche, date de clôture, motif de perte, détail, produit perdu, justificatif, concurrent, observations du TC), carnet (montant commandé, montant livré) | Voir 1.3. |
| `Activite` | type (appel, visite chantier, rendez-vous, email, devis, relance, note, changement de statut), date, contenu, affaire ou client, auteur | Chronologie des comptes rendus, par affaire et par client. |
| `LivraisonPrevue` | affaire, année, mois, montant | Prévision de livraison mensuelle du carnet. |
| `Reclamation` | numéro `REC-AAAA-NNN`, date de réception, client, affaire, projet, ville, description, support (mail, fax, verbal, téléphone, écrit), origine (décideur, responsable chantier, technicien de suivi, TC), nature (produits, 9 natures de service, autre), étape, enregistrée par ; traitement (service concerné parmi 6, responsable, délai 24 h, 48 h ou plus de 48 h, échéance, type de traitement corriger, indemniser, remplacer ou autre, action menée, visa, nombre de relances, date d'escalade) ; vérification (date prévue, résultat efficace, non efficace ou non effectué, commentaire, visa) ; analyse (commentaire, action corrective, numéro de fiche progrès, visa, date de clôture) | Circuit en 4 étapes, voir 1.3. |
| `DemandePlafond` | client, demandeur, plafond actuel, montant demandé, modalité, garantie (caution bancaire, hypothèque, les deux, COFACE, nantissement du fonds de commerce, aucune), motif, statut, avis du DC (texte, favorable, auteur, date), décision (montant accordé, modalité, conditions, auteur, date) | Commercial, avis du directeur commercial, décision du DG. |
| `OuvertureCompte` | client (une par client), étape (validation manager, revue ressources, saisie comptabilité, terminée, refusée), traces de chaque étape, commentaire | Voir 1.3. |
| `Objectif` | commercial, année, montant | Unique par commercial et année. |
| `ChiffreAffaire` | client, commercial au moment de la saisie, année, mois, décade (1, 2 ou 3), montant HT | **Saisi à la main ou importé.** |
| `CaPrevu` | région, année, mois, décade, montant | Prévisions par région. |
| `Creance` | client, date de situation, 7 tranches d'âge (moins de 20 j, 20 à 40, 40 à 60, 60 à 90, 90 à 120, 120 à 180, plus de 180), impayés, BL non facturés | **Photo importée** de la balance âgée. |
| `Impaye` | client, libellé (ex. IMP LCN), date, échéance, montant, régularisé le | **Saisi à la main.** |
| `Reglement` | client, date, montant, mode, référence, saisi par | **Saisi à la main.** |
| `Notification` | utilisateur, titre, lien, lu | Stockée, créée par les circuits. |

### 1.2 Écrans (src/app/(app)/), écran par écran

| Écran | Contenu | Qui |
|---|---|---|
| Tableau de bord `/` | KPI : CA du mois, réalisé ou objectif à date (barre), taux de conversion ; le quatrième indicateur diffère : créances à plus de 60 jours pour la direction, prospects devenus clients pour le TC. Réalisation par commercial, pipeline par étape (nombre et CA estimé), affaires accrochées ce mois, « À traiter » (plafonds, ouvertures, réclamations hors délai), « Mon année », balance âgée, sources des affaires accrochées, actions en retard ou proches (7 jours), bouton du rapport hebdomadaire, « Nouvelle affaire ». Redirection des services supports vers leur file (qualité, logistique, technicien, ressources, comptabilité vers `/validations` ou `/reclamations`). | Direction, TC, secrétariat |
| Prospects `/prospects` | Liste par source et statut, recherche (société, ville, contact), filtres statut, source, commercial ; création `/prospects/nouveau` ; import `/prospects/import` ; export CSV `/prospects/export` (direction). | Direction, TC, secrétariat |
| Import de prospects | Fichier .xlsx ou .csv (5 Mo), titre possible avant l'en-tête, colonnes reconnues dans tout ordre (Société, Contact ou Nom, Fonction, Téléphone ou GSM ou WhatsApp, Email, Ville, Produits, Commercial par email ou nom, Référence, Commentaire), source et détail choisis, commercial par défaut. Doublons ignorés et listés, prospects non affectés comptés, commentaire versé en note. | Direction, TC |
| Affaires `/affaires` | Vue tableau par étape (colonnes du pipeline) ou liste ; recherche (client, projet, ville, BET, architecte) ; filtres commercial, source, statut ; création `/affaires/nouvelle` ; modification `/affaires/[id]/modifier`. | Direction, TC (les siennes), technicien (celles qu'il étudie) |
| Fiche affaire `/affaires/[id]` | Projet ; prescripteurs et décideur (coordonnées masquées aux TC) ; étude et offre (cases, formats, technicien, dates) ; « Faire avancer l'affaire » (changer de statut, clôturer ratée avec motif, concurrent, produit perdu, justificatif) ; prochaine action ; chronologie et ajout de compte rendu. | Idem |
| Clients et prescripteurs `/clients` | Onglet clients (recherche nom, code, ville) ; onglet prescripteurs avec ajout. | Tous |
| Fiche client `/clients/[id]` | Qualification (statut prospect) ; identité et contact (masqués aux TC) ; affaires ; chronologie et compte rendu ; ouverture de compte (étapes et actions) ; crédit client (plafond, demande, avis, décision) ; modification `/clients/[id]/modifier`. | Tous (TC : son portefeuille) |
| Carnet de commandes `/carnet` | Affaires accrochées pas entièrement livrées : commandé, livré, reliquat, prévisions sur 6 mois, non planifié ; visibilité en mois de CA (reliquat ÷ CA moyen des 3 derniers mois) ; filtre commercial ; saisie en grille ; passage automatique en « concrétisée » quand livré ≥ commandé. | Direction, TC, logistique |
| Réclamations `/reclamations` | KPI (ouvertes, hors délai, délai moyen, traitements efficaces) ; filtres étape, retard, recherche ; nouvelle `/reclamations/nouvelle` ; fiche `/reclamations/[id]` (identification, traitement, vérification, analyse, réaffectation). Badge des réclamations hors délai dans le menu. | Tous, selon le périmètre |
| Objectifs `/objectifs` | Équipe : attendu à date, réalisé, réalisation, conversion ; par commercial : objectif, entonnoir de conversion (contact, en étude, devis remis, négociation, accrochée, avec taux d'étape), motifs de perte, clients ; saisie des objectifs. « Mes objectifs » pour le TC. | Direction, TC |
| Chiffre d'affaires `/saisie-ca` | Onglets : saisie du CA (grille client × décade, totaux en direct, import Excel ou CSV par code client) ; prévisions par région et décade ; suivi réalisé, prévu, écart par décade et région avec cumuls ; CA par client sur cinq ans avec export CSV. Navigation par mois. | DC, DG, admin |
| Recouvrement `/recouvrement` | KPI (total des créances, plus de 60 jours, impayés en cours, recouvré 7 jours) ; balance âgée par client ou par commercial avec sous-totaux et total général, assurance crédit, alerte « plafond dépassé » ; choix de la date de situation ; impayés à régulariser (retard, bouton régulariser) ; règlements des 7 derniers jours ; import de la balance, saisie d'une situation, d'un règlement, d'un impayé. | Direction, TC (ses clients), comptabilité |
| Validations `/validations` | À traiter par vous (plafonds et ouvertures selon le rôle) ; mes demandes en cours ; notifications (marquer lu, tout marquer lu). Badge du menu. | Tous |
| Utilisateurs `/utilisateurs` | Création avec mot de passe provisoire, rôle, région, désactivation, réinitialisation. | Admin, DC |
| Mon compte `/compte` | Changement de mot de passe. | Tous |
| Rapport `/rapport` | Excel « Rapport global » : CA par commercial (mois, cumul, objectif à date, réalisation, nombre de clients), affaires (prospectées, accrochées, taux de transformation, carnet, carnet en mois de CA), recouvrement (+40 j, +60 j, impayés, recouvré de la semaine, total) ; onglet « Affaires en cours ». | Direction |
| Connexion, sortie | Session JWT HS256 en cookie. | |

### 1.3 Règles et logique (src/lib/)

- **Pipeline** (`StatutAffaire`) : contact, en étude, devis remis, négociation, accrochée, concrétisée ; ratée à part. Passer en étude fixe le début d'étude ; devis remis fixe la date d'offre ; accrochée ou concrétisée fixe accroche et clôture, recopie le CA estimé en montant commandé, efface motif, concurrent et prochaine action ; revenir en arrière efface les dates de clôture. Chaque changement crée une activité « changement de statut ».
- **Clôture ratée** : motif obligatoire (prix, qualité des produits, qualité de service, modalités de paiement, délai de livraison, relation avec le prescripteur, autre), concurrent créé à la volée.
- **Taux de conversion** : affaires accrochées (accrochées et concrétisées) ÷ affaires clôturées (accrochées, concrétisées, ratées) dont la clôture tombe dans l'année.
- **Attendu à date** : objectif annuel × part de l'année écoulée. **Réalisation** : CA depuis le 1er janvier ÷ attendu à date.
- **Entonnoir** : affaires créées dans l'année ayant atteint chaque étape (une ratée compte jusqu'à l'étape que ses dates prouvent).
- **Périmètre** : direction (admin, DG, DC, manager) voit tout ; TC ses affaires et ses clients ; technicien les affaires qu'il étudie ; un TC ne crée pas d'affaire sur le client d'un autre.
- **Masquage** : téléphones et emails des clients, prospects et décideurs masqués **à tous sauf la direction (admin, DG, DC, manager) et le secrétariat** (`voitCoordonnees`) : TC, technicien, Qualité, logistique, ressources et comptabilité ne les voient pas (affichés « Masqué »). Qui ne voit pas peut seulement compléter une coordonnée manquante.
- **Pilotage** : seuls DC, DG et admin fixent les objectifs et saisissent le CA.
- **Ouverture de compte** : demandée sur un prospect qui a au moins RC et IF ; manager commercial (ou DC) valide, direction des ressources (ou DG) revoit, comptabilité client saisit le code client (unique) ; le prospect devient client. Refus avec motif à toute étape, le demandeur est notifié ; une demande refusée peut être refaite.
- **Plafond de crédit** : une demande à la fois par client ; avis du DC (favorable, défavorable ou refus direct), puis décision du DG (montant et modalité accordés, conditions) qui met à jour le plafond du client. Une demande présentée par le DC porte son avis d'office.
- **Réclamations** : saisie par secrétariat, TC, manager, DC, DG ou admin. Périmètre (`filtreReclamations`) : direction, secrétariat et Qualité voient tout ; le TC voit celles de ses clients ou qu'il a enregistrées ; un autre service voit celles dont il est responsable ou qu'il a enregistrées. Échéance = date d'enregistrement plus le délai, recalculée au renvoi en traitement et à la réaffectation ; le responsable désigné vise le traitement (date de vérification par défaut à 7 jours) ; la Qualité vérifie (non efficace ou non effectué : commentaire obligatoire, retour en traitement avec nouvelle échéance et relance comptée) puis analyse (action corrective : numéro de fiche progrès obligatoire) et clôture. Délais : 24 h, 48 h, plus de 48 h = 5 jours (à confirmer avec BECOMAR). **Escalade** au DC et au responsable une seule fois par échéance dépassée, déclenchée au chargement des pages. Réaffectation par le DC tant que la réclamation est en traitement.
- **Carnet** : modifiable par le TC de l'affaire et par direction et logistique. Une affaire accrochée sans montant commandé compte pour son **CA estimé** (`montantCommande ?? caEstime`).
- **Recouvrement** : saisie et import par admin, DC, DG, comptabilité ; total d'une ligne de balance = sept tranches + impayés + BL non facturés, comparé au plafond (alerte « plafond dépassé ») ; régularisation d'un impayé par admin, DC, DG ou comptabilité.
- **Notifications** : stockées, comptées dans le menu ; destinataires par rôle (tous les comptes actifs du rôle) et par personne :

| Événement | Destinataires dans Accroch' | Dans PROGIX (par droit, `IUtilisateursLookup.AvecDroitAsync`) |
|---|---|---|
| Réclamation créée | le responsable désigné | le responsable désigné |
| Traitement visé | rôle Qualité | détenteurs de `com_reclamations_qualite` |
| Renvoi en traitement (non efficace) | le responsable | le responsable |
| Réclamation clôturée | l'auteur et le commercial du client | l'auteur et le commercial titulaire chez la société |
| Hors délai (escalade) | rôle DC et le responsable | détenteurs de `com_reclamations_reaffectation` et le responsable |
| Réaffectation | le nouveau responsable | le nouveau responsable |
| Ouverture demandée | valideurs de l'étape 1 (manager, DC, admin) | détenteurs de `com_ouverture_validation` |
| Ouverture : étape suivante | valideurs de l'étape suivante | détenteurs de `com_ouverture_revue`, puis de `com_ouverture_saisie` |
| Ouverture refusée | le demandeur | le demandeur |
| Compte ouvert | le demandeur et le commercial | le demandeur et le commercial titulaire |
| Plafond demandé | rôle DC (ou DG si demandé par le DC) | détenteurs de `com_plafond_avis` (ou `com_plafond_decision`) |
| Avis favorable du DC | rôle DG | détenteurs de `com_plafond_decision` |
| Plafond refusé ou accordé | le demandeur (et le DC) | le demandeur et l'auteur de l'avis |

Règle de société : un compte limité à une société n'est pas averti pour une pièce de l'autre société.

## 2. Correspondance avec PROGIX

Rappel : un module ne lit jamais les tables d'un autre ; il passe par une interface de `Progix.SharedKernel/Contracts.cs`. Les contrats sont désormais **écrits dans le code** (lot 0) : leur signature exacte fait foi, section 2.4. **[nouveau]** : posé au lot 0 ; **[existant]** : déjà là.

### 2.1 Ce qui existe déjà

| Accroch' | PROGIX | Contrat |
|---|---|---|
| Client (statut client) | Partenaire de type client final ou entreprise de construction, ou client d'au moins un projet (BUSINESS_RULES 14) ; contacts de la fiche ; contrôle des doublons (ICE ou CIN bloquant, nom ou téléphone en avertissement, point d'accès `/api/partenaires/doublons-probables`). | `IPartenairesLookup` [existant] : `NomsAsync`, `FichesAsync`, `RechercherAsync`, `LegalAsync`, `IdentitesAsync`. Ajouts [nouveau] : `CoordonneesAsync`, `ClientsAsync` (ce dernier s'appuie sur `IProjetsLookup.ClientsDesProjetsAsync` [nouveau], implémentée dans le module **Projets** : le module Partenaires n'utilisait pas `IProjetsLookup`). |
| Prescripteurs | Partenaires de tout type (architecte, BET, BCT, et le maître d'ouvrage parmi tous les partenaires, décision D12) ; intervenants du projet (`IProjetsLookup.IntervenantsAsync`). | `IPartenairesLookup` [existant]. |
| Identité légale RC, IF, patente | Champs du partenaire (plus l'ICE, absent d'Accroch'). | `LegalAsync` [existant]. |
| Commercial | Qualité « Proposé comme commercial » ; commercial porté par le projet et recopié sur les devis. | `IUtilisateursLookup.ParQualiteAsync` [existant] ; `IProjetsStatut.DefinirCommercialAsync` [nouveau] (la méthode existante `DefinirCommercialSiAbsentAsync` est une reprise unique, à ne pas détourner, réserve L3). |
| Affaire accrochée, commandé (projets) | Devis validés non remplacés. **Le carnet est en HT** (`NetHT`) ; balance et plafond sont en TTC (réserve L9). | `IDevisLookup.ValidesAsync` [existant] ; `IDevisLookup.ValidesParProjetsAsync` [nouveau]. |
| Commandé (vente directe) | Commande de vente CMD, créée depuis un devis ou **sans devis** (réserve L6). | `ICarnetVentes` [nouveau]. |
| Devis remis | Devis de projet envoyé ; devis de vente **signé** (il n'a pas d'état « envoyé », réserve L5). | `IPiecesAffaire` [nouveau]. |
| Livré, BL non facturés | Bons de livraison et d'intervention (Facturation) ; BL de vente directe (Négoce). | `ICarnetProjets`, `ICarnetVentes` [nouveaux]. |
| CA réalisé | Factures moins avoirs non annulés, **net HT** (pour une facture de livraison, `NetHT` = `TotalHT` moins l'acompte déjà facturé, réserve B1). | `IChiffreAffairesClients` [nouveau], Facturation et Négoce. |
| Créances, balance âgée | Factures non soldées (reste = facturé moins avoirs moins réglé imputé) en post-tension **et** en vente directe. La fiche 360° (`/api/clients/{id}/synthese`) ne couvre que la post-tension, client par client : elle ne sert pas d'étalon (réserve B4) ; le calcul s'appuie sur `Imputation.Imputer` (existant) et se compare à `IEncoursProjet` et à la liste des factures. | `ICreancesClients` [nouveau], Facturation et Négoce. |
| Impayés | Chèques ou effets retournés impayés (`Encaissement.RetourneImpaye`) en post-tension ; à ajouter en vente directe (lot 3). | `ICreancesClients` [nouveau]. |
| Règlements | Encaissements (hors remboursements, non annulés) et paiements clients du négoce. | `ICreancesClients` [nouveau]. |
| Utilisateurs, rôles, mot de passe | Paramétrage > Utilisateurs (fonction, société imposée), « Fonctions et droits ». | Identity existant (décision D20). |
| Notifications | Cloche (`components/notifications.tsx`) sur `/api/notifications/etapes` ; courriels aux directeurs. | Deuxième source `/api/notifications/commercial` [nouveau, lot 0], lue par la cloche au lot 13. |
| Sociétés | `APT` et `BBR`, compte limité (`FiltreEntite`, `VoitEntite`, `RefusEntite`, `IEntitesPieces`). | `IEntitesPieces` [existant], implémenté aussi par Commercial (lot 0). |
| Périmètre du TC | Fonction « seulement ses affectations ». | Claim existant, appliqué par le service `Perimetre` (lot 0). |
| Fichiers | Module Fichiers, contexte par cible. | `IContexteFichiers` [existant], contextes `commercial_reclamation` et `commercial_fiche` (lot 0). |
| Excel, tâches de fond, écrans en direct | ClosedXML, Hangfire, `IntercepteurChangements`. | Aucun : référencés par le module au lot 0. |

### 2.2 Ce qu'il faut ajouter

| Élément | Où | Lot |
|---|---|---|
| Prospects et fiches commerciales (qualification, source, segment, produits d'intérêt, identité complémentaire), conditions **par société** (décision D13 : titulaire, région, code client, plafond, assurance, conditions de paiement), historique du titulaire | Commercial | 0 (schéma), 5 |
| Création d'un partenaire depuis un prospect, doublons de la fiche, compléter une coordonnée vide, ajouter un contact | Partenaires (`IPartenairesEcriture`) | 1 |
| Coordonnées, liste des clients | Partenaires (`IPartenairesLookup`), Projets (`ClientsDesProjetsAsync`) | 1 |
| Commercial du projet aligné sur l'affaire | Projets (`IProjetsStatut.DefinirCommercialAsync`) | 1 |
| Type « Maître d'ouvrage » non exclusif (décision D12) | Partenaires (constante, trame d'import, `clients/types.ts`) | 1 |
| Listes paramétrables, services des réclamations rattachés à des fonctions (D17), régions commerciales (D10), équipe (D20), concurrents, paramètres | Commercial | 0 (schéma, valeurs de départ), 16 |
| Affaires, liens vers les pièces, comptes rendus, prévisions de livraison, demande d'étude | Commercial | 6 |
| Réclamations | Commercial | 8 |
| Ouvertures de compte et demandes de plafond, par société | Commercial | 7 |
| Objectifs par commercial et par société (D7), CA prévu, CA historique (D9) | Commercial | 9a |
| Photos hebdomadaires de la balance (D14), commentaires de suivi des impayés (D15) | Commercial | 10 |
| Retour impayé en vente directe (mêmes règles qu'en post-tension, 2026-12-02) | Négoce (migration `negoce`) | 3 |
| Commandé par projet en une fois, état des devis, appels de `ISuiviAffaires` | Devis | 4 |
| Livré et facturé par projet, CA, pièces ouvertes, retours impayés, règlements | Facturation | 2 |
| Commandes de vente, CA, pièces ouvertes, retours impayés, règlements, état des devis de vente | Négoce | 3 |
| Avancement des affaires poussé (accélérateur), réaffectation de société | Commercial (`ISuiviAffaires`, `IReaffectationEntite`) | 0 (branchés), 6 |

**Exclusion des cessions** (réserve B2, décision D18) : les cinq contrats de lecture financiers (`IChiffreAffairesClients`, `ICreancesClients`, `ICarnetProjets` pour ses bons, `ICarnetVentes`, `IPiecesAffaire`) excluent la fiche « société du groupe » (`PartenaireFiche.EntiteGroupe`), avec un test par contrat. Sinon le même marché compterait deux fois au carnet, et la balance porterait une créance de BECOMAR sur AFRICA PT.

### 2.3 Ce qui disparaît parce que PROGIX le donne déjà

| Accroch' V1 | Remplacé par |
|---|---|
| Saisie et import du CA par client et par décade | CA lu sur factures et avoirs ; décade déduite de la date. |
| Import de la balance âgée, saisie d'une situation, choix d'une date de situation passée | **Balance du jour** calculée sur les pièces ouvertes, plus des **photos hebdomadaires** enregistrées par la tâche de fond pour comparer dans le temps (décision D14). Une date passée ne se recalcule pas : les règlements, retours et avoirs sont lus dans leur état du jour (réserve B4). |
| Saisie d'un règlement | Encaissements de PROGIX (la comptabilité client reçoit ce droit). |
| Saisie d'un impayé et marquage « régularisé » | Retours impayés de PROGIX ; régularisation **constatée** (décision D15) ; la colonne « impayés » devient un **« dont »**, jamais ajouté au total (réserve B3). |
| Commandé et livré saisis dans le carnet | Devis validés, commandes de vente, bons ; seules les prévisions de livraison restent saisies. |
| Passage manuel en « concrétisée » | Automatique (décision D16). |
| Export CSV des tiers vers PROGIX, import des clients depuis PROGIX | Les clients sont les partenaires. **L'export de la liste des prospects est gardé** en Excel, pour la direction commerciale (réserve C12). |
| Utilisateurs, « Mon compte », connexion propre | Identity de PROGIX. |
| Escalade au chargement des pages | Tâche Hangfire toutes les 15 minutes. |

Ce qui reste à saisir : prospects (et leur import), fiches et conditions, affaires, comptes rendus, prévisions de livraison, réclamations, demandes de plafond et ouvertures de compte, objectifs, CA prévu, CA historique (import unique).

### 2.4 Signatures des contrats (gelées au lot 0, complétées entre les paliers 1 et 2 puis 3 et 4)

Le texte exact est dans `backend/src/Progix.SharedKernel/Contracts.cs`, section « Activité commerciale » et ajouts aux interfaces existantes ; résumé. Ajouts du 2026-12-13, passe entre les paliers 1 et 2 (`docs/commercial/BESOINS_FICHIERS_GELES.md`) : `IUtilisateursLookup.ParFonctionsAsync`, `IProjetsLookup.ActivitesAsync`, `ICategoriesArticlesLookup`. Ajouts de la passe entre les paliers 3 et 4 : `PartenaireLegal.Rc` et `IdentifiantFiscal`, `LibellesTypesPartenaire`, `IPiecesAffaire.DevisDuClientAsync`, avis `livre` d'un bon de livraison de projet (Facturation).

| Contrat | Méthodes | Implémenté par (lot) |
|---|---|---|
| `IPartenairesLookup` (ajouts, implémentation par défaut vide) | `CoordonneesAsync(ids)` → `CoordonneesPartenaire(Id, Telephone, Email, Contacts)` ; `ClientsAsync(texte, page, taille)` → `PageClients(Total, ClientResume(Id, Nom, Type, Ville, Ice))` | Partenaires (1) |
| `IPartenairesEcriture` | `DoublonsAsync(nom, telephone, ice, cin)` → `DoublonsPartenaire(Bloquants, Probables)` ; `CreerAsync(NouveauPartenaire, malgreDoublonsProbables, par)` → `CreationPartenaire(Id?, Doublons, Refus?)` ; `CompleterCoordonneesAsync(id, telephone, email)` ; `AjouterContactAsync(id, ContactPartenaire)` | Partenaires (1) |
| `IPartenairesLookup.LegalAsync` (ajout) | `PartenaireLegal(..., Rc, IdentifiantFiscal)` : champs dédiés d'une personne morale (nuls sinon), au lieu de lire la chaîne `Identifiants` | Partenaires (fait, passe des paliers 3 et 4) |
| `LibellesTypesPartenaire` | `Labels` (code → libellé des huit types) ; `Libelle(code)` ; `TypesPartenaire.Labels` des Partenaires le reprend | noyau (fait, passe des paliers 3 et 4) |
| `IProjetsLookup` (ajout) | `ClientsDesProjetsAsync()` | Projets (1) |
| `IProjetsStatut` (ajout) | `DefinirCommercialAsync(projetId, commercialId, nom)` → refus ou null | Projets (1) |
| `IDevisLookup` (ajout) | `ValidesParProjetsAsync(ids)` → `CommandeProjet(ProjetId, NetHT, TotalTTC, PremiereValidation, DallesCommandees)` | Devis (4) |
| `IUtilisateursLookup` (ajouts) | `EntitesImposeesAsync(ids)` ; `ParFonctionsAsync(codes)` → personnes actives des fonctions données (rôle = code de la fonction), pour le responsable d'une réclamation (D17) | Identity (fait) ; utilisé par le lot 8 |
| `IProjetsLookup` (ajout) | `ActivitesAsync()` → `ActiviteResume(Code, Libelle, Actif, Prestation)`, désactivées comprises | Projets (fait) ; validation du produit d'intérêt (lot 16) |
| `ICategoriesArticlesLookup` | `CategoriesAsync()` → `CategorieArticleResume(Id, Libelle, Actif)`, désactivées comprises | Négoce (fait) ; validation du produit d'intérêt (lot 16) |
| `IPiecesAffaire` (par `IEnumerable<>`) | `Source` ; `PiecesAsync(cibles)` → `PieceAffaire(Source, Type, Id, CibleId, Numero, Version, Etat, Entite, ClientId, MontantHT, MontantTTC, EnvoyeLe, ValideLe)` ; `DevisDuClientAsync(clientId, entite)` (implémentation par défaut vide) : devis de vente du client ni refusés ni annulés | Devis (4), Négoce (3) ; `DevisDuClientAsync` : Négoce (passe des paliers 3 et 4, candidats du lot 12) |
| `ICarnetProjets` | `LivraisonsAsync(projetIds)` → `LivraisonsProjet(ProjetId, Entite, LivreHT, FactureHT, NonFactureTTC, DallesLivrees)` | Facturation (2) |
| `ICarnetVentes` | `CommandesAsync(commandeIds?, clientId?, entite?)` → `CommandeVenteResume(Id, Numero, Entite, ClientId, ProjetId, DevisId, Date, Etat, TotalHT, LivreHT, FactureHT, EntierementLivree)` | Négoce (3) |
| `IChiffreAffairesClients` (par `IEnumerable<>`) | `Source` ; `LignesAsync(du, au, entite?)` → `LigneChiffreAffaires(Source, Type, PieceId, Numero, Entite, ClientId, ProjetId, CommandeVenteId, Activite, Date, MontantHT, MontantTTC)` ; avoir à sa date, montants négatifs ; `MontantHT` = net HT | Facturation (2), Négoce (3) |
| `ICreancesClients` (par `IEnumerable<>`) | `Source` ; `PiecesOuvertesAsync(entite?)` → `PieceOuverte(..., ResteTTC, EffetsEnPortefeuille)` (reste négatif exclu) ; `RetoursImpayesAsync(entite?)` → `RetourImpaye(..., Regularise)` ; `ReglementsAsync(du, au, entite?)` → `ReglementClient` | Facturation (2), Négoce (3) |
| `ISuiviAffaires` | `PieceChangeeAsync(EvenementPiece(Source, Type, CibleId?, PieceId, Evenement, RejetDOffice))`, événements : envoye, signe, valide, rejete, remplace, annule, supprime, commande_creee, livre, restaure | Commercial (0 : journalisé ; 6 : recalcul). Appelé par Devis (4), Négoce (3) et Facturation (bon de livraison de projet, passe des paliers 3 et 4), après l'enregistrement, erreurs journalisées. |

Constantes partagées : `SourcesPieces` (projets, negoce), `TypesPiece`, `EvenementsPiece`.

**Précisions apportées par les lots livrés** (détail dans `docs/commercial/regles-lot-N.md`) :

| Contrat | Précision | Lot |
|---|---|---|
| `IPartenairesEcriture.CreerAsync` | Personne physique : `Nom` s'écrit « prénom nom » (premier mot = prénom ; un seul mot : refus) ; ICE gardé pour une personne morale seulement, CIN pour une physique ; refus avec le message de l'écran et les doublons. | 1 |
| `IPartenairesEcriture.DoublonsAsync` | Une seule règle avec l'écran et l'import (`DoublonsPartenaires`) ; personne physique comparée sans civilité, dans les deux ordres ; fiches archivées comprises ; cinq probables au plus. | 1 |
| `CompleterCoordonneesAsync` | Une coordonnée renseignée est refusée sans comparaison (même valeur identique) ; tout ou rien ; refus sur une fiche « société du groupe ». | 1 |
| `ClientsAsync` | `ClientResume.Type` est le code du type ; page de 1 à 100 ; recherche sur raison sociale, nom, prénom, ville. | 1 |
| `DefinirCommercialAsync` | Le commercial déjà en place reste accepté même inactif ; marque le commercial comme choisi (la reprise depuis les devis ne s'applique plus). | 1 |
| `IChiffreAffairesClients` (projets) | Une facture annulée par avoir total reste comptée à sa date, l'avoir la compense à la sienne ; ancienne facture d'acompte comptée, la livraison suivante pour son net ; activité du projet, `post_tension` à défaut. | 2 |
| `IChiffreAffairesClients` (négoce) | `MontantHT` = total HT (pas d'acompte) ; activité `vente_directe` ; `CommandeVenteId` = commande de la facture (aussi pour un avoir). | 3 |
| `ICreancesClients` (projets) | Restes égaux à `IEncoursProjet` et à la liste des factures ; bon non facturé valorisé comme sa future facture, **acompte déjà facturé déduit**, sans échéance ; retour régularisé dalle par dalle (factures soldées, ou paiement d'avance recouvert par des règlements encaissés depuis le retour ; un effet de remplacement non échu ne régularise pas) ; **les règlements comprennent les effets non échus** (le mode est rendu : au lot 10 de les écarter du « recouvré 7 jours » s'il le faut). | 2 |
| `ICreancesClients` (négoce) | `EffetsEnPortefeuille` vaut toujours 0 (un effet de vente directe n'a pas d'échéance) ; bons non entièrement facturés valorisés en TTC au prix de la commande, quantités facturées imputées aux bons les plus anciens ; retour régularisé quand sa facture est soldée (une facture annulée ne régularise pas, à confirmer). | 3 |
| `ICarnetProjets` | Une ligne par projet demandé (zéros si rien n'est livré), sauf client du groupe ; livré au prix net du devis validé sans déduire l'acompte ; un bon émis ne s'annule pas (rien n'est filtré). | 2 |
| `ICarnetVentes` | Sans identifiant, client ni société : toutes les commandes ; annulées comprises ; commande sans devis : `DevisId` nul. | 3 |
| `IPiecesAffaire` (projets) | Toutes les versions, **brouillons compris** ; un devis envoyé échu se lit « expire » ; montants `NetHT` et `TotalTTC` ; client du projet lu à jour. | 4 |
| `IPiecesAffaire` (négoce) | Devis : cible = lui-même, `EnvoyeLe` = signature, `ValideLe` = création de sa commande ; commande : cible = devis d'origine sinon elle-même ; version toujours 1. | 3 |
| `IDevisLookup.ValidesParProjetsAsync` | Devis « valide » seulement ; projet sans devis validé absent ; dalles commandées = celles du document remis (post-tension : ligne avec surface et prix ; prix libre : toutes les zones, même à 0 DH). Pas de filtre des cessions (une affaire ne lie qu'un projet de son client). | 4 |
| `ISuiviAffaires`, source projets | Envoi : `envoye` ; validation : `remplace` des devis remplacés, `rejete` avec `RejetDOffice` des devis annulés d'office, puis `valide` ; rejet : `rejete` ; nouvelle version : `remplace` pour l'ancienne ; **suppression d'un brouillon : `supprime`, puis `restaure` pour la version précédente qui reprend son état** (ajouté entre les paliers 1 et 2) ; signature interne, relecture, duplication, expiration : rien. | 4 |
| `ISuiviAffaires`, source négoce | Devis de vente signé : `signe` ; refusé, annulé, supprimé : `rejete`, `annule`, `supprime` ; commande créée (avec ou sans devis) : `commande_creee` ; commande annulée, supprimée : `annule`, `supprime` ; bon de livraison créé : `livre` (type `commande_vente`). L'annulation d'un bon n'envoie rien (recalcul). | 3 |
| `ISuiviAffaires`, bon de projet | Création d'un bon de livraison de projet : `livre` (source projets, type `bl`, cible le projet, pièce le bon), après l'enregistrement et le marquage des dalles ; panne journalisée, bon jamais bloqué. L'affaire liée se concrétise dès le bon de la dernière dalle commandée. | passe des paliers 3 et 4 |
| `IPartenairesEcriture.DoublonsAsync` (lecture commerciale) | Un probable trouvé par le seul téléphone n'est pas nommé à qui n'a pas `com_coordonnees` : « Un client ou partenaire de PROGIX (même téléphone) », sans identifiant, type ni ville (création, import, rattachement, ouverture de compte). Le contrat ne change pas : l'anonymat se fait dans le module Commercial. | 5, passe des paliers 3 et 4 |
| `Fiches.PourPartenaireAsync` | Délègue à `Rattachement.FichePourPartenaireAsync` : fiche cliente pour un type client (client final, entreprise de construction) ou un partenaire déjà facturé, prospect sinon, aucune pour une société du groupe (D3, D18). `Rattachement` et `PiecesAffaires` sont des services `Scoped` du module (à injecter, plus à construire à la main). | 5, 6, passe des paliers 3 et 4 |
| `ICreancesClients` et `IChiffreAffairesClients` lus par le Commercial | Passage client à la première facture non annulée vérifié à la lecture (fiche, prospects, rattachement) et chaque nuit (`RecalculAffaires` → `VerifierFacturesAsync`). | 5, 6 |

**Routes livrées par d'autres modules et lues par les écrans commerciaux** : `POST /api/negoce/encaissements/{id}/retour-impaye` (lot 3, droit `negoce_annulation_ventes`) ; `GET /api/commercial/parametres/referentiels` (lot 16, ouvert à toute personne connectée : listes, régions, équipe, services, concurrents, délais) à utiliser par les formulaires des lots 6, 7, 11, 12 et 13 ; `GET /api/commercial/reclamations/options` (lot 8) ; `GET /api/commercial/partenaires?q=&pageSize=` (passe des paliers 3 et 4 : recherche de partenaires de tout type en lecture seule pour rattacher une fiche, `com_tiers` M ou `com_prospects` M, deux caractères au moins, sociétés du groupe exclues, réponse `{ total, items: [{ id, nom, type, typeLabel, ville }] }` sans coordonnées ; `PartenaireCombo` avec l'option `commercial`).

**Règles des lots 5, 6, 7, 11 et 13 à respecter par les lots suivants** (détail dans `docs/commercial/regles-lot-N.md`) :

- Réponses : chaque téléphone et courriel passe par `Masquage` sous la forme `{ valeur, masquee }` ; `typeLabel` accompagne le code `type` d'un partenaire (identité de la fiche, clients, prescripteurs, doublons, recherche) ; un écran n'écrit plus de libellé de type en dur.
- Fiches (lot 5) : un partenaire n'a qu'une fiche (réunion au rattachement) ; nom unique par clé normalisée parmi les fiches non rattachées (index unique filtré, migration `NomsValidateursEtDoublonProspect`) ; titulaire par société avec historique daté (`Portefeuille.TitulaireA` pour l'attribution du CA, lot 9a).
- Affaires (lot 6, compléments pour le lot 12) : `GET /affaires?partenaireId=` ou `?ficheId=` et `partenaireId` dans chaque ligne ; `GET /affaires/{id}/candidats` rend `projets`, `devisVente` et `commandes` ; qui détient `etudes_affectation` lie le projet créé depuis une demande d'étude (`POST /affaires/{id}/liens`, type projet seulement), le commercial reçoit un avis. Statut recalculé à l'ouverture du détail, à chaque avis des modules et chaque nuit ; la liste ne recalcule pas ; concrétisée jamais à la main ; seules comptent les pièces du client et de la société de l'affaire ; livraisons prévues HT par mois (lot 10 pour le carnet à plusieurs affaires).
- Crédit (lot 7) : chaque étape se juge par sa fonctionnalité ; une demande à la fois par fiche et par société ; l'ouverture et le plafond ne bloquent rien (D3, D5) ; le plafond accordé alimente l'alerte du lot 10. Les détails d'ouverture et de plafond rendent le nom de chaque intervenant (`validationParNom`, `revueParNom`, `saisieParNom`, `avisDCParNom`, `decisionParNom`) avec sa date ; `GET /commercial/validations` rend aussi `modaliteDemandee` d'un plafond.
- Écrans (lots 11 et 13) : boutons selon les `droits` de la réponse ; doublons par `PanneauDoublons` (sans bouton pour un probable anonyme, `id` nul) ; la cloche fusionne `/notifications/etapes` et `/notifications/commercial` et propose « Tout marquer comme lu » (`POST /notifications/commercial/tout-lu`).

## 3. Architecture

### 3.1 Module `Progix.Modules.Commercial` (schéma `commercial`), posé au lot 0

**Fichiers du module** (gelés après le lot 0 sauf ceux attribués à un lot en section 6) : `CommercialModule.cs` (tous les services, les 16 fichiers de points d'accès et les 3 tâches de fond déjà branchés), `Domain/` (entités et constantes), `Infrastructure/` (DbContext, migration `Commercial`, valeurs de départ, numérotation, implémentations), `Application/` (services transverses et tâches), `Endpoints/` (un fichier par lot).

**Tables** (migration unique `20261213202630_Commercial`, 23 tables ; types et longueurs dans `Infrastructure/CommercialDbContext.cs`, tout héritant d'`Entity` : `Id`, `CreatedAt`, `UpdatedAt` ; montants `numeric(14,2)` ; listes en `text[]`) :

| Table | Colonnes | Index |
|---|---|---|
| `fiches` | PartenaireId?, RaisonSociale, CleDoublon, Statut (prospect, client), StatutProspect, Source, SourceDetail?, Segment?, Ville?, Zone?, Adresse?, ContactNom?, ContactFonction?, Telephone?, Email?, Nature (morale, physique, autre), Ice?, Rc?, IdentifiantFiscal?, Patente?, Cin?, FormeJuridique?, Capital?, RepresentantLegal?, ObjetSocial?, Banque?, ProduitsInteret[], ImportRef?, DevenuClientLe?, Archive | PartenaireId unique (non nul), CleDoublon, Statut |
| `conditions_societe` | FicheId, Entite, CommercialId?, CommercialNom?, RegionId?, CodeClient?, CodeTarifaire?, ModePaiement?, DelaiPaiement?, PlafondCredit?, PlafondModalite?, AssuranceCredit?, CompteOuvertLe? | (FicheId, Entite) unique ; (Entite, CodeClient) unique non nul ; (Entite, CommercialId) |
| `historique_portefeuille` | FicheId, Entite, CommercialId, CommercialNom, Du, Au? | (FicheId, Entite, Du) |
| `regions` | Nom, Ordre, Actif | Nom unique |
| `equipe` | UserId, Nom, RegionId?, Initiales?, DansStatistiques | UserId unique |
| `listes` | Type (source, segment, produit, motif_perte, nature_service), Code, Libelle, Ordre, Actif, Activite?, CategorieArticleId? | (Type, Code) unique |
| `services_reclamation` | Code, Libelle, Ordre, Actif, Fonctions[] | Code unique |
| `concurrents` | Nom, Ville? | Nom unique |
| `affaires` | Code, Entite, FicheId, CommercialId, CommercialNom, Projet, TypeProjet?, Ville?, Adresse?, Surface?, CaEstime?, Produits[], Source, Statut, DateAppelOffre?, DateDebutLivraison?, ObservationsMarche?, MaitreOuvrageId?, ArchitecteId?, BetId?, BctId?, Decideur (Nom, Fonction, Telephone, Email)?, étude (PlanArchiRecu, PlanArchiFormat?, PlanBARecu, PlanBAFormat?, OptimisationEtude, EtudeComparative, EtudeParasismique, PlanDePose, PriseDeCotes, DevisUnite?, TechnicienId?, TechnicienNom?, DebutEtude?, DateOffre?, EtudeDemandeeLe?), ProchaineAction?, ProchaineActionDate?, résultat (DateAccroche?, DateCloture?, MotifPerte?, MotifPerteDetail?, ProduitPerdu?, JustificatifPerte?, ConcurrentId?, ObservationsTC?), RecalculeLe? | (Entite, Code) unique ; (Entite, Statut) ; CommercialId ; FicheId ; TechnicienId |
| `liens_affaire` | AffaireId, Type (projet, devis_vente, commande_vente), CibleId, Numero?, Libelle?, LiePar | (Type, CibleId) unique ; AffaireId |
| `activites` | Type, Date, Contenu, AffaireId?, FicheId?, AuteurId? (nul : trace de PROGIX), AuteurNom | AffaireId ; FicheId |
| `livraisons_prevues` | AffaireId, Annee, Mois, Montant (HT) | (AffaireId, Annee, Mois) unique |
| `reclamations` | Numero, Entite, DateReception, FicheId, AffaireId?, ProjetId?, PieceType?, PieceId?, Projet?, Ville?, Description, Support, Origine, NatureProduits[], NatureServices[], NatureAutre?, Etape, EnregistreeParId, EnregistreeParNom, ServiceCode?, ResponsableId?, ResponsableNom?, Delai, Echeance?, TypeTraitement?, TypeTraitementAutre?, ActionMenee?, TraitementViseLe?, TraitementViseParId?, NombreRelances, EscaladeLe?, VerificationPrevueLe?, VerificationResultat?, VerificationCommentaire?, VerificationViseeLe?, VerificationViseeParId?, AnalyseCommentaire?, ActionCorrective?, FicheProgresNumero?, AnalyseLe?, AnalyseParId?, ClotureeLe? | (Entite, Numero) unique ; (Etape, Echeance) ; FicheId ; ResponsableId |
| `demandes_plafond` | FicheId, Entite, DemandeurId, DemandeurNom, PlafondActuel?, MontantDemande, ModaliteDemandee?, Garantie, GarantieDetail?, Motif?, Statut, AvisDC?, AvisDCFavorable?, AvisDCParId?, AvisDCLe?, MontantAccorde?, ModaliteAccordee?, Conditions?, DecisionParId?, DecisionLe? | (FicheId, Entite) ; Statut |
| `ouvertures_compte` | FicheId, Entite, Etape, DemandeParId, DemandeParNom, DemandeLe, ValidationParId?, ValidationLe?, RevueParId?, RevueLe?, SaisieParId?, SaisieLe?, Commentaire? | (FicheId, Entite) unique ; Etape |
| `objectifs` | CommercialId, Entite, Annee, Montant | (CommercialId, Entite, Annee) unique |
| `ca_prevu` | RegionId, Entite, Annee, Mois, Decade, Montant | (RegionId, Entite, Annee, Mois, Decade) unique |
| `ca_historique` | PartenaireId, Entite, Annee, Montant, ImportePar | (PartenaireId, Entite, Annee) unique |
| `photos_balance` | DateSituation, Entite, PartenaireId, CommercialId?, Moins20j, De20a40j, De40a60j, De60a90j, De90a120j, De120a180j, Plus180j, Echu, DontImpayes, DontEffets, BlNonFactures, Total | (DateSituation, Entite, PartenaireId) unique |
| `suivis_impayes` | Source, EncaissementId, Entite, Commentaire, ParId, ParNom | (Source, EncaissementId) |
| `avis` | UserId, Genre, Titre, Texte, Lien, Par?, Lu | (UserId, Lu, CreatedAt) |
| `parametres` | Cle (clé primaire), Valeur | |
| `compteurs` | Cle (clé primaire), Valeur | |

**Valeurs de départ** (`Infrastructure/DonneesDeDepart.cs`, posées une fois par liste) : sources, segments, produits d'intérêt, motifs de perte et natures de service d'Accroch' ; six services des réclamations et leurs fonctions (décision D17) ; paramètres (24 h, 48 h, 120 h, vérification à 7 jours, alerte des actions à 7 jours, avis conservés 6 mois).

**Numérotation** (`Infrastructure/Numerotation.cs`) : `AFF-00001-2026` et `RCL-00001-2026`, par société et par an (`REC` est pris par les reçus).

**Droits des points d'accès** (réserve B6) : `ControleDroits.cs` ne reçoit **aucune** règle pour `/api/commercial`. Chaque point d'accès pose sa condition par `Exige(...)` (une fonctionnalité, ou une condition sur plusieurs droits), et lit son périmètre dans le service `Perimetre`. Cela permet les circuits (la comptabilité client écrit sur une ouverture sans `com_tiers` en modification), le responsable désigné d'une réclamation et le technicien d'étude. `IEntitesPieces` (lot 0) déclare `commercial/affaires`, `commercial/reclamations`, `commercial/plafonds`, `commercial/ouvertures` ; le suivi d'un impayé et toute action sur une pièce sans société dans son chemin vérifient la société dans le point d'accès (`RefusEntite`, réserve B3).

**Routes** (préfixe `/api/commercial`) : `a-traiter` (fait) ; `prospects` (liste, création, `import` aperçu puis confirmation, `import/trame.xlsx`, `export.xlsx`) ; `fiches/{id}` (fiche, conditions par société, statut prospect, `rattacher`, `activites`, `affecter`, `coordonnees`) ; `clients` ; `prescripteurs` ; `affaires` (liste et colonnes, création, modification, `{id}/statut`, `{id}/perte`, `{id}/activites`, `{id}/etude`, `{id}/prochaine-action`, `{id}/liens`, `{id}/pieces`, `{id}/demande-etude`) ; `ouvertures` (demande, `{id}/etape`) ; `plafonds` (demande, `{id}/avis`, `{id}/decision`) ; `validations` ; `reclamations` (liste et indicateurs, création, `{id}/traiter`, `{id}/verifier`, `{id}/analyser`, `{id}/reaffecter`) ; `objectifs` ; `chiffre-affaires` (`realise`, `previsions`, `suivi`, `annuel`, `historique`, `export.xlsx`) ; `carnet` (et `previsions`) ; `recouvrement` (balance, photos) ; `impayes/{source}/{id}/suivi` ; `tableau-de-bord` ; `rapport.xlsx` ; `parametres`. Avis : `/api/notifications/commercial` (fait).

**Tâches de fond** (enregistrées par le module, `InitializeAsync`) : `commercial-escalade-reclamations` toutes les 15 minutes (lot 8), `commercial-recalcul-affaires` chaque nuit à 2 h (lot 6 ; purge des avis faite au lot 0), `commercial-photo-balance` le lundi à 5 h (lot 10).

### 3.2 Services transverses (lot 0, gelés)

| Service | Rôle |
|---|---|
| `Application/Perimetre.cs` | Fiches, affaires et réclamations visibles (règles de BUSINESS_RULES 15), société par défaut, droit de lire les coordonnées. |
| `Application/Masquage.cs` | Coordonnée lue ou nulle ; « masquée » ; valeur à enregistrer (compléter une valeur vide seulement). |
| `Application/ServiceAvis.cs` | Avis par personne ou par droit, filtre de société, purge. |
| `Application/Fiches.cs` | Fiche d'un partenaire existant créée à la première utilisation ; nom normalisé (`Cle`). |
| `Infrastructure/Numerotation.cs` | Numéros AFF et RCL. |

### 3.3 D'un prospect à un client, sans doublon (lot 5)

1. **Prospect** : fiche sans partenaire. Doublon refusé sur le nom normalisé parmi les fiches, et contrôlé parmi les partenaires par `IPartenairesEcriture.DoublonsAsync` (même règle que la fiche partenaire, réserve L4) : un partenaire existant est proposé au lieu d'un nouveau prospect.
2. **Rattachement** au premier des cas : création d'un projet ou d'un devis de vente depuis l'affaire, demande d'ouverture de compte, demande explicite. `CreerAsync` : ICE ou CIN connu, refus bloquant et rattachement au partenaire trouvé ; même nom ou téléphone, avertissement et choix ; type par défaut « client final » ; nature morale si ICE ou RC, **physique avec CIN** pour une personne, sinon « autre ». Après le rattachement, identité légale et contacts vivent sur la fiche partenaire ; contact et identité du prospect sont vidés de la fiche commerciale ; une coordonnée vide s'y complète par `CompleterCoordonneesAsync` (réserve C3).
3. **Client** (décision D3) : fin de l'ouverture de compte chez une société, ou d'office dès la première facture ; alerte sans blocage.
4. Un partenaire n'a qu'une fiche (index unique). Les partenaires clients existants reçoivent leur fiche à la première utilisation (`Fiches.PourPartenaireAsync`).

### 3.4 Affaire, projet, devis et vente directe (lots 6 et 12)

- Liens : projet (post-tension, autres activités, services), devis de vente, commande de vente (créée avec ou sans devis). Une pièce n'est liée qu'à une affaire, du même client et de la même société. La recherche de projet d'un technico-commercial se limite, côté serveur, aux projets du client et de la société de l'affaire (section 4, point 6 de la revue).
- **Source de vérité** : la lecture des pièces (`IPiecesAffaire`, `ICarnetProjets`, `ICarnetVentes`), recalculée à l'ouverture de l'affaire et chaque nuit ; `ISuiviAffaires` n'est qu'un accélérateur (réserve L10).
- **Statuts** (décision D4) : vers l'avant, devis remis (devis de projet envoyé, devis de vente signé), accrochée (devis validé, commande créée), concrétisée (décision D16 : toutes les dalles ou zones du devis validé ont un bon non annulé, ou commande entièrement livrée ; pas de comparaison de montants, la surface du bon pouvant différer de celle du devis, réserve L8). **En recul** (devis validé rejeté, devis remplacé sans successeur validé, commande annulée ou supprimée, projet supprimé, dalles extraites, client du projet changé) : retour à « négociation », activité tracée, avis au commercial ; jamais « ratée » d'office ; un devis rejeté d'office à la validation d'un autre ne produit rien ; un lien vers une pièce supprimée reste affiché « supprimée ». Projet restauré : recalcul.
- **Après le lien**, le projet fait foi pour ville, adresse, surface et intervenants (`IntervenantsAsync`) ; l'affaire garde sa copie d'avant le lien (réserve L12). Lier un projet aligne son commercial (décision D2, `DefinirCommercialAsync`).
- **Demander l'étude** (décision D8) : avis aux détenteurs de `etudes_affectation` ; l'ingénieur crée le projet (panneau `projets/projet-sheet.tsx` ouvert par `projets/page.tsx?nouveau=1`, prérempli ; au retour, l'écran ajoute le lien ; si le lien échoue, le projet existe et l'affaire propose de le lier, réserve L2). Le technico-commercial voit numéro, état, montant et PDF du devis signé de ses affaires, sans le menu Devis. **Mise en œuvre décidée (2026-12-13)** : le PDF servi est le devis **signé et cacheté par le client** (contexte de fichiers `devis_signe`, `IDevisDocuments.ContexteSigne`), lu par le contrat existant `IFichiersContenu` (`ListerAsync` puis `LireAsync`) et servi au lot 6 par `GET /api/commercial/affaires/{id}/pieces/{devisId}/pdf`, après contrôle du périmètre de l'affaire et du lien (le devis doit appartenir à un projet lié). `/api/devis/{id}/pdf` reste fermé au technico-commercial. Le PDF produit par PROGIX (signature électronique, QR code) n'est pas servi (il demanderait un contrat de rendu). **Les brouillons sont masqués au technico-commercial** : `/pieces` ne lui renvoie que les devis sortis du brouillon (le contrat, lui, renvoie toutes les versions).
- **Technicien d'étude** : une personne de qualité ingénieur. Sans droit sur les affaires, il ne voit que les siennes et y écrit l'étude et l'offre et les comptes rendus (section 6 de la revue, points 2 et 3).

### 3.5 Calculs

- **CA commercial HT** (décisions D1, D2) : net HT des factures moins avoirs (avoir à sa date), Facturation et Négoce additionnés avec détail par activité, cessions exclues. Attribution : commercial de l'affaire liée, sinon du projet, sinon titulaire à la date de facture, sinon ligne « Non affecté » (la somme retombe sur le total). Décades : 1 à 10, 11 à 20, 21 à la fin.
- **Attendu à date, réalisation, taux de conversion des affaires, entonnoir, motifs** : formules d'Accroch' ; libellé « Taux de conversion des affaires », distinct du taux de conversion des devis du négoce.
- **Carnet** en HT : commandé moins livré des pièces liées ; affaire accrochée sans pièce : CA estimé, « estimé, à relier » (D16) ; prévisions sur six mois, non planifié, visibilité = reliquat ÷ CA moyen des trois derniers mois complets.
- **Balance** (D14, D15) : du jour, âge depuis la date de facture, tranches d'Accroch', colonne « échu » ; reste négatif à zéro ; « dont effets en portefeuille » et « dont impayés » compris dans les tranches ; total = tranches + bons non facturés, comparé au plafond **de la société** ; recouvré 7 jours ; photo hebdomadaire.
- **Réclamations** : échéance = enregistrement + délai, recalculée au renvoi et à la réaffectation ; escalade une fois par échéance.

### 3.6 Sociétés APT et BBR

- Affaires, réclamations, ouvertures et demandes de plafond portent une société ; conditions par société (D13) ; objectifs par commercial et par société (D7) ; CA prévu et historique par société.
- Société par défaut : celle du compte, sinon BBR ; un projet lié impose la sienne ; une réaffectation la fait suivre (`IReaffectationEntite`, lot 0).
- Fiche commerciale commune. Un compte limité voit les fiches de son portefeuille, et seulement les pièces, chiffres et créances de sa société. **Écart voulu** avec BUSINESS_RULES 1 (synthèse 360° complète pour un compte limité) : CA, carnet et créances commerciaux sont filtrés par société (réserve L14).
- Un avis ne part pas vers un compte limité à l'autre société.

### 3.7 Masquage et avis

- Masquage côté serveur (service `Masquage`) pour prospects, clients, contacts, prescripteurs et décideurs ; réponse `coordonneesMasquees: true`. Le droit est élargi par rapport à Accroch' (réserve C2) : directeur commercial, manager, secrétariat, comptabilité client, responsable administratif, chef de projet, administrateur.
- Avis : table `avis`, point d'accès `/api/notifications/commercial` (format `{ maintenant, items }` des avis d'étapes) ; destinataires et événements : table de la section 1.3 ; purge au-delà de 6 mois.

## 4. Rôles et droits

### 4.1 Fonctions d'origine (version 9 du catalogue, posées au lot 0)

| Code | Libellé | `VoitMontants` | Qualités | Périmètre | Page d'arrivée |
|---|---|---|---|---|---|
| `technico_commercial` | Technico-commercial | faux (réserve L13) | commercial | seulement ses affectations | `/commercial` |
| `directeur_commercial` | Directeur commercial | vrai | commercial | tout | `/commercial` |
| `manager_commercial` | Manager commercial | vrai | commercial | tout | `/commercial` |
| `comptabilite_client` | Comptabilité client | vrai | aucune | tout | `/commercial/recouvrement` |
| `secretariat_commercial` | Secrétariat commercial | faux | aucune | tout | `/commercial/reclamations` |

- **Agent commercial** (décision D6) : marqué « retiré » dans `Roles.cs` ; au passage d'une base en version 9, ses comptes passent au technico-commercial et la fonction vidée est supprimée (`IdentitySeeder`) ; une base neuve ne la crée plus ; le bouton « Ajouter » des commerciaux d'un projet crée un technico-commercial. Conséquence signalée : les anciens agents commerciaux perdent la liste Projets (le technico-commercial n'a que le menu commercial) ; à rétablir dans « Fonctions et droits » si le métier le veut.
- **Fonctions réglées à la main** (section 6, point 1 de la revue) : au passage en version 9, une fonction d'origine déjà réglée reçoit automatiquement les fonctionnalités « Activité commerciale » à leur niveau d'origine, le reste de son réglage ne bougeant pas (`Droits.GroupesCompletes`, `DroitsFonctions.Completements`). Une fonction **créée** (code `fonction_...`) les reçoit à « aucun » : étape de mise en service, lister ces fonctions et leur donner les droits voulus avant d'ouvrir le module.

### 4.2 Correspondance des rôles d'Accroch'

| Rôle Accroch' | Fonction PROGIX |
|---|---|
| ADMIN | Directeur (accès complet) ; comptes et fonctions au directeur et au chef de projet (D20). |
| DIRECTEUR_GENERAL | `directeur` : décision des plafonds. |
| DIRECTEUR_COMMERCIAL, MANAGER_TC, TC, SECRETARIAT, COMPTABILITE | Les cinq nouvelles fonctions. |
| QUALITE | `responsable_qualite` (vérification et analyse ; consultation des réclamations). |
| TECHNICIEN d'étude | `ingenieur`, `ingenieur_chef` (qualité ingénieur, D8). |
| LOGISTIQUE | `responsable_logistique` (carnet, consultation des réclamations). |
| RESSOURCES | `responsable_administratif` (revue des ouvertures). |

### 4.3 Catalogue (groupe « Activité commerciale », 23 fonctionnalités)

`com_tableau` (C), `com_prospects` (S), `com_import_prospects` (✓), `com_export_prospects` (✓, réserve C12), `com_tiers` (M), `com_coordonnees` (✓), `com_portefeuille` (✓), `com_affaires` (S), `com_carnet` (M), `com_objectifs` (M), `com_ca` (M), `com_recouvrement` (C), `com_impayes_suivi` (✓, commentaire de suivi, la régularisation étant constatée), `com_reclamations` (M), `com_reclamations_qualite` (✓), `com_reclamations_reaffectation` (✓), `com_ouverture_validation` (✓), `com_ouverture_revue` (✓), `com_ouverture_saisie` (✓), `com_plafond_avis` (✓), `com_plafond_decision` (✓), `com_rapport` (✓), `com_parametres` (M). Codes : `Droits.Com*`.

### 4.4 Matrice d'origine (codée au lot 0, `Droits.cs`)

DIR a l'accès complet. Cases vides : aucun.

| Fonctionnalité | TC | DCOM | MCOM | SEC | CCLI | RA | RQ | RL | IC, ING | CP | ADM |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `com_tableau` | C | C | C | C | | C | | | | C | C |
| `com_prospects` | M | S | S | M | | | | | | C | C |
| `com_import_prospects` | ✓ | ✓ | ✓ | ✓ | | | | | | | |
| `com_export_prospects` | | ✓ | ✓ | | | | | | | | |
| `com_tiers` | M | M | M | M | C | C | | | | C | C |
| `com_coordonnees` | | ✓ | ✓ | ✓ | ✓ | ✓ | | | | ✓ | ✓ |
| `com_portefeuille` | | ✓ | ✓ | | | | | | | | |
| `com_affaires` | M | S | S | C | | | | | (périmètre) | C | C |
| `com_carnet` | M | M | M | | | C | | M | | C | C |
| `com_objectifs` | C | M | C | | | | | | | C | |
| `com_ca` | C | M | C | | C | C | | | | C | C |
| `com_recouvrement` | C | C | C | | C | C | | | | C | C |
| `com_impayes_suivi` | | ✓ | | | ✓ | ✓ | | | | | |
| `com_reclamations` | M | M | M | M | | | C | C | | C | |
| `com_reclamations_qualite` | | | | | | | ✓ | | | | |
| `com_reclamations_reaffectation` | | ✓ | | | | | | | | | |
| `com_ouverture_validation` | | ✓ | ✓ | | | | | | | | |
| `com_ouverture_revue` | | | | | | ✓ | | | | | |
| `com_ouverture_saisie` | | | | | ✓ | | | | | | |
| `com_plafond_avis` | | ✓ | | | | | | | | | |
| `com_plafond_decision` | | | | | | | | | | | |
| `com_rapport` | | ✓ | ✓ | | | | | | | ✓ | |
| `com_parametres` | | M | | | | | | | | M | |

Droits existants donnés aux nouvelles fonctions : DCOM `montants`, `clients` M, `devis` C, `negoce_devis` C, `livraisons` C, `factures` C, `paiements` C, `negoce_factures` C ; MCOM `montants`, `clients` C, `devis` C, `negoce_devis` C ; CCLI `montants`, `clients` C, `factures` C, `paiements` M, `negoce_factures` M et `negoce_annulation_ventes` (règle « qui écrit un document de vente l'annule ») ; SEC `clients` C ; TC aucun.

Hors matrice, par condition dans les points d'accès : le **responsable désigné** d'une réclamation la voit et la traite (D17) ; le **technicien d'étude** voit ses affaires et y écrit l'étude et les comptes rendus.

### 4.5 Comptes de test

Créés par le serveur (`Seed__DemoUsers=true`, mot de passe `Progix#2026`) : `technico.commercial`, `directeur.commercial`, `manager.commercial`, `comptabilite.client`, `secretariat.commercial` (vérifié sur la base locale le 2026-12-13). Sur une base existante, les comptes « agent commercial » (`agent.commercial`, `rim.sqalli` en démonstration) deviennent technico-commerciaux.

Comptes nommés à ajouter par le lot 17 : `nabil.fassi` (directeur commercial), `hind.alami` (manager commercial), `omar.bennani` et `karim.lahlou` (technico-commerciaux, BBR), `salma.rami` (technico-commerciale, APT), `khadija.senhaji` (comptabilité client), `meryem.bouzid` (secrétariat commercial, BBR).

## 5. Écrans

Identité de PROGIX : `web/src/components/ui/`, IBM Plex, `formatDH`, `formatDate`, `lireNombre`, `filtrerDecimal`, pages en colonnes ou en liste, cartes sur téléphone, `FiltresSocieteActivite`, `useRelecture`. Rien de la charte Accroch'. Fichiers communs posés au lot 0 dans `web/src/app/(app)/commercial/commun/` : `libelles.ts` (libellés et tons des codes), `types.ts` (types communs), `coordonnee.tsx` (affichage d'une coordonnée masquée).

### 5.1 Écrans

| Chemin (`web/src/app/(app)/`) | Écran | Lot |
|---|---|---|
| `commercial/page.tsx` | Synthèse commerciale (direction, ou « Bonjour » pour le TC) | 15c |
| `commercial/prospects/` | Prospects, création, import, export | 11 |
| `commercial/clients/` | Portefeuille et prescripteurs | 11 |
| `commercial/fiches/[id]/` | Fiche commerciale en sections ; sections crédit (ouverture, plafond) ajoutées au lot 13 | 11, 13 |
| `commercial/affaires/` (liste et colonnes, `[id]`, édition) | Affaires | 12 |
| `commercial/reclamations/` (liste, `[id]`, nouvelle) | Réclamations | 14 |
| `commercial/validations/` | À traiter, mes demandes, avis | 13 |
| `commercial/objectifs/`, `commercial/chiffre-affaires/` | Objectifs, CA commercial HT | 15a |
| `commercial/carnet/`, `commercial/recouvrement/` | Carnet, balance âgée et impayés | 15b |
| `commercial/parametres/` | Paramètres commerciaux (sous `/commercial`, pas dans Paramétrage, pour que le directeur commercial y accède sans le droit `parametrage`, réserve C11) | 16 |
| `tableau-de-bord/synthese-commerciale.tsx` | Bloc d'accueil (nom distinct de `tableau-de-bord/commercial.tsx`, qui existe déjà) | 15c |

### 5.2 Menu (`web/src/lib/nav.ts`, fait au lot 0)

```
Commercial
  (sans titre)          Devis · Clients et partenaires
  Activité commerciale  Synthèse commerciale · Prospects · Affaires · Carnet de commandes
  Suivi des clients     Portefeuille clients · Réclamations · Recouvrement · Validations
  Pilotage commercial   Objectifs · CA commercial · Paramètres commerciaux
```

Entrées `cTableau`, `cProspects`, `cAffaires`, `cCarnet`, `cClients`, `cReclamations`, `cRecouvrement`, `cValidations`, `cObjectifs`, `cCa`, `cParametres`. `OU` : Validations s'ouvre avec une action d'un circuit (ouverture, plafond) ; Affaires avec le droit Études (technicien d'étude) ; Réclamations avec `com_reclamations_qualite`. `web/src/lib/auth.tsx` recopie toutes les fonctionnalités `com_*` dans les droits d'écran. Pastilles : `layout.tsx` lit `/api/commercial/a-traiter` (clés `cValidations`, `cReclamations`). Une page pas encore livrée affiche « Écran en cours de développement ».

## 6. Lots de développement

**Simple** : un développeur suit un modèle existant (Sonnet 5.5, effort moyen). **Complexe** : transversal ou délicat (Opus 5.5, effort moyen).

### 6.1 Règles de travail des lots parallèles (section 5.2 de la revue)

1. Aucun lot ne modifie `docs/BUSINESS_RULES.md`, `docs/PROGRESS.md`, `docs/NEXT_STEPS.md`, `docs/DECISIONS.md`, `README.md` ni ce document. Chaque lot écrit ses règles et constats dans **`docs/commercial/regles-lot-N.md`** ; le coordinateur les fusionne à la fin de chaque palier.
2. **Fichiers gelés** après le lot 0 : `Contracts.cs`, `Droits.cs`, `Roles.cs`, `ControleDroits.cs`, `Program.cs`, `Progix.Api.csproj`, `Progix.sln`, `CommercialModule.cs`, `Progix.Modules.Commercial.csproj`, `CommercialDbContext.cs`, `Domain/*.cs` du module Commercial existants, `Application/{Perimetre,Masquage,ServiceAvis,Fiches}.cs`, `Infrastructure/{Numerotation,DonneesDeDepart,EntitesPiecesCommercial,ReaffectationCommercial}.cs`, `Endpoints/{ATraiter,Avis}Endpoints.cs`, `web/src/lib/nav.ts`, `web/src/lib/auth.tsx`, `web/src/app/(app)/layout.tsx`, `web/src/app/(app)/commercial/commun/*`, et l'infrastructure des tests d'intégration `backend/tests/Progix.IntegrationTests/Infrastructure/*` (dont `BaseDeTest.Substituer<T>` : ajouter un contrat à `BaseDeTest.Substituables` passe par le coordinateur). Un besoin de changement se demande au coordinateur, qui le fait seul entre deux paliers.
3. **Migrations** : celle du schéma `commercial` ne se crée que par le coordinateur, entre deux paliers. La seule autre migration prévue est celle du lot 3, dans le schéma `negoce`.
4. Chaque lot livre la liste des fichiers qu'il a touchés ; **un fichier hors de sa liste (section 6.2) est un motif de rejet**. Un nouveau fichier de logique peut s'ajouter dans les dossiers de son lot s'il porte un nom propre au lot (préfixe ou nom listé).
5. Un agent par arbre de travail git (worktree), fusion par le coordinateur.
6. Fin de chaque lot : `dotnet build backend/Progix.sln` sans erreur ni avertissement, `dotnet test backend/Progix.sln` (avec `PROGIX_TEST_PG`), un test xUnit par règle ajoutée, et pour un lot d'écran `npx tsc --noEmit`, `npm run lint`, `npm run build`.
7. Revue du conseiller après le lot 0, puis après les lots 2 et 3 (contrats financiers) avant de lancer 9a et 10.

### 6.2 Lots, complexité, dépendances et fichiers exacts

Abréviations : `C/` = `backend/src/Modules/Progix.Modules.Commercial/`, `T/` = `backend/tests/Progix.Tests/`, `I/` = `backend/tests/Progix.IntegrationTests/`, `W/` = `web/src/app/(app)/`. « Créé » ou « modifié » ; chaque lot crée aussi `docs/commercial/regles-lot-N.md`.

**Lot 0, socle** (Complexe, fait) : voir 6.3.

**Palier 1** (en parallèle, après la revue du lot 0)

| Lot | Complexité | Dépend de | Fichiers | Critère de fin |
|---|---|---|---|---|
| **1. Partenaires et Projets** : `IPartenairesEcriture`, `CoordonneesAsync`, `ClientsAsync` (cessions exclues), type « Maître d'ouvrage » non exclusif (D12) ; `ClientsDesProjetsAsync`, `DefinirCommercialAsync` | Complexe | 0 | Créés : `backend/src/Modules/Progix.Modules.Partenaires/Application/DoublonsPartenaires.cs`, `.../Partenaires/Infrastructure/PartenairesEcriture.cs`, `T/Partenaires/PartenairesEcritureTests.cs`, `I/CommercialPartenairesTests.cs`. Modifiés : `.../Partenaires/Endpoints/PartenairesEndpoints.cs` (la règle des doublons passe dans `DoublonsPartenaires`), `.../Partenaires/Endpoints/ImportPartenaires.cs`, `.../Partenaires/Domain/Partenaire.cs`, `.../Partenaires/Infrastructure/PartenairesLookup.cs`, `.../Partenaires/PartenairesModule.cs`, `backend/src/Modules/Progix.Modules.Projets/Infrastructure/ProjetsLookup.cs`, `W/clients/types.ts` | Doublons identiques par le contrat et par l'écran (ICE bloquant, nom et téléphone en avertissement) ; une coordonnée existante n'est pas remplacée. |
| **2. Facturation** : `IChiffreAffairesClients` (net HT, avoir à sa date), `ICreancesClients` (sur `Imputation.Imputer`, reste négatif exclu, effets en portefeuille, retour régularisé constaté), `ICarnetProjets` ; cessions exclues | Complexe | 0 | Créés : `backend/src/Modules/Progix.Modules.Facturation/Infrastructure/ChiffreAffairesFacturation.cs`, `.../Facturation/Infrastructure/CreancesFacturation.cs`, `.../Facturation/Infrastructure/CarnetProjetsFacturation.cs`, `T/Facturation/CommercialFacturationTests.cs`, `I/CommercialFacturationTests.cs`. Modifié : `.../Facturation/FacturationModule.cs` | Jeu fixe : ancienne facture d'acompte, avoir partiel et total, chèque retourné puis régularisé, effet non échu, cession. Restes égaux à `IEncoursProjet` et à la liste des factures (pas à la fiche 360°). |
| **3. Négoce** : retour impayé d'un paiement client (migration `negoce`, point d'accès, écran) ; `IChiffreAffairesClients`, `ICreancesClients`, `ICarnetVentes`, `IPiecesAffaire` (devis de vente) ; appels de `ISuiviAffaires` (devis signé, commande créée, annulée, supprimée, livraison) | Complexe | 0 | Créés : `backend/src/Modules/Progix.Modules.Negoce/Application/CommercialNegoce.cs`, `.../Negoce/Infrastructure/Migrations/<horodatage>_RetourImpayeVente.cs` et son `.Designer.cs`, `T/Negoce/CommercialNegoceTests.cs`, `I/CommercialNegoceTests.cs`. Modifiés : `.../Negoce/Domain/Ventes.cs`, `.../Negoce/Infrastructure/Migrations/NegoceDbContextModelSnapshot.cs`, `.../Negoce/Endpoints/FacturesEndpoints.cs`, `.../Negoce/Endpoints/DevisEndpoints.cs`, `.../Negoce/Endpoints/SignaturesEndpoints.cs`, `.../Negoce/Endpoints/LivraisonsEndpoints.cs`, `.../Negoce/NegoceModule.cs`, `W/ventes-directes/factures/detail.tsx` | Retour impayé avec les règles de la post-tension ; commande sans devis acceptée (`CibleId` nul) ; cession exclue des quatre contrats. |
| **4. Devis** : `ValidesParProjetsAsync`, `IPiecesAffaire` (devis de projet), appels de `ISuiviAffaires` à l'envoi, la validation, le rejet (rejet d'office marqué), le remplacement, l'expiration | Complexe | 0 | Créés : `backend/src/Modules/Progix.Modules.Devis/Infrastructure/PiecesAffaireDevis.cs`, `T/Devis/SuiviAffairesDevisTests.cs`, `I/CommercialDevisTests.cs`. Modifiés : `.../Devis/Infrastructure/DevisLookup.cs`, `.../Devis/Endpoints/DevisEtatsEndpoints.cs`, `.../Devis/Domain/ValidationDevis.cs`, `.../Devis/DevisModule.cs` | Une panne simulée de `ISuiviAffaires` ne bloque ni validation ni rejet ; aucun test existant des devis ne change. |
| **8. Réclamations** : circuit en quatre étapes, services et responsables (D17), délais réglables (D11), escalade, réaffectation, traces dans la chronologie, avis, pièces jointes | Simple | 0 | Créés : `C/Domain/CircuitReclamation.cs`, `T/Commercial/ReclamationsTests.cs`, `I/CommercialReclamationsTests.cs`. Modifiés : `C/Endpoints/ReclamationsEndpoints.cs`, `C/Application/EscaladeReclamations.cs`, `C/Infrastructure/FichiersReclamation.cs` | Responsable sans droit commercial qui traite sa réclamation ; escalade unique par échéance ; société respectée. |
| **16. Paramètres commerciaux** : régions, équipe, listes, services des réclamations et leurs fonctions, concurrents, délais (API et écran) | Simple | 0 | Créés : `W/commercial/parametres/page.tsx` (et ses composants dans ce dossier), `I/CommercialParametresTests.cs`. Modifié : `C/Endpoints/ParametresEndpoints.cs` | Le directeur commercial règle tout sans le droit `parametrage`. |

**Palier 2**

| Lot | Complexité | Dépend de | Fichiers | Critère de fin |
|---|---|---|---|---|
| **5. Prospects et fiches** : prospects, import (aperçu, confirmation, trame) et export Excel, fiches et conditions par société, rattachement, portefeuille et historique, comptes rendus de fiche, prescripteurs | Complexe | 0, 1 | Créés : `C/Application/Rattachement.cs`, `C/Application/ImportProspects.cs`, `C/Application/Portefeuille.cs`, `T/Commercial/ProspectsTests.cs`, `I/CommercialProspectsTests.cs`. Modifiés : `C/Endpoints/ProspectsEndpoints.cs`, `C/Endpoints/FichesEndpoints.cs`, `C/Endpoints/PrescripteursEndpoints.cs` | Import d'un fichier de l'application salon ; doublon proposé au lieu d'être créé ; aucune coordonnée lisible par un TC dans aucune réponse. |

**Palier 3** (en parallèle)

| Lot | Complexité | Dépend de | Fichiers | Critère de fin |
|---|---|---|---|---|
| **6. Affaires** : pipeline et dates, perte et concurrents (création à la volée), comptes rendus, étude et offre (technicien d'étude), prochaine action, liens et pièces (brouillons masqués au TC), PDF du devis signé et cacheté par `IFichiersContenu` (`GET /api/commercial/affaires/{id}/pieces/{devisId}/pdf`, D8), demande d'étude, statuts automatiques et reculs (D4, D16 ; événements des lots 3 et 4, `restaure` compris), recalcul quotidien, `SuiviAffaires` ; alignement du commercial du projet (`DefinirCommercialAsync`) | Complexe | 1, 3, 4, 5 | Créés : `C/Domain/Pipeline.cs`, `C/Application/PiecesAffaires.cs`, `T/Commercial/AffairesTests.cs`, `I/CommercialAffairesTests.cs`. Modifiés : `C/Endpoints/AffairesEndpoints.cs`, `C/Application/RecalculAffaires.cs`, `C/Infrastructure/SuiviAffaires.cs` | Devis lié validé : accrochée ; rejeté ensuite : négociation avec avis ; brouillon supprimé puis version restaurée : accrochée de nouveau ; lien refusé entre sociétés ou clients différents ; PDF servi au TC pour un devis de ses affaires seulement. |
| **7. Crédit client** : ouvertures de compte et plafonds par société, validations à traiter, avis (destinataires par `ServiceAvis.AvertirDetenteursAsync`, personnes d'une fonction par `IUtilisateursLookup.ParFonctionsAsync` au besoin) | Simple | 5 | Créés : `C/Domain/Circuits.cs`, `T/Commercial/CreditTests.cs`, `I/CommercialCreditTests.cs`. Modifiés : `C/Endpoints/CreditEndpoints.cs`, `C/Endpoints/ValidationsEndpoints.cs`, `C/Infrastructure/FichiersFiche.cs` | Les deux circuits joués de bout en bout avec les comptes de test ; la comptabilité client écrit sur l'ouverture sans `com_tiers` en modification. |
| **11. Écrans prospects, portefeuille, fiche** (listes des formulaires lues par `GET /api/commercial/parametres/referentiels`) | Simple | 5 | Créés : `W/commercial/prospects/` (`page.tsx`, `import.tsx`, `prospect-sheet.tsx`), `W/commercial/clients/page.tsx`, `W/commercial/fiches/[id]/page.tsx` et ses sections `W/commercial/fiches/[id]/{identite,conditions,chronologie,affaires}.tsx` | Parcours prospect, rattachement et conditions par société à l'écran. |
| **14. Écrans réclamations** | Simple | 8 | Créés : `W/commercial/reclamations/` (`page.tsx`, `[id]/page.tsx`, `nouvelle.tsx`) | Circuit complet à l'écran avec le responsable désigné, la Qualité et la logistique. |

**Palier 4** (en parallèle)

| Lot | Complexité | Dépend de | Fichiers | Critère de fin |
|---|---|---|---|---|
| **9a. CA, objectifs, statistiques** : CA commercial HT et attribution (D1, D2 ; commercial du projet par `IProjetsLookup.ProjetsAsync`), objectifs par société (D7), CA prévu et suivi, CA sur cinq ans, import du CA historique (D9), réalisation, conversion, entonnoir, motifs (facture annulée par avoir total : facture et avoir chacun à sa date, règle du lot 2) | Complexe | 2, 3, 6 | Créés : `C/Application/ChiffreAffaires.cs`, `C/Application/Statistiques.cs`, `T/Commercial/ChiffreAffairesTests.cs`, `I/CommercialChiffreAffairesTests.cs`. Modifiés : `C/Endpoints/ObjectifsEndpoints.cs`, `C/Endpoints/ChiffreAffairesEndpoints.cs` | Somme par commercial (avec « Non affecté ») égale au total ; avoirs à leur date ; net HT. |
| **12. Écrans affaires** : colonnes et liste, fiche, édition, demande d'étude, PDF du devis signé, création du projet et du devis de vente depuis l'affaire avec reprise en cas d'échec du lien ; sélecteur d'affaire du client dans la saisie d'une réclamation (besoin du lot 14) | Complexe | 6 | Créés : `W/commercial/affaires/` (`page.tsx`, `colonnes.tsx`, `[id]/page.tsx`, `edition.tsx`, `pieces.tsx`). Modifiés : `W/projets/projet-sheet.tsx`, `W/projets/page.tsx`, `W/ventes-directes/devis/edition.tsx`, `W/ventes-directes/devis/page.tsx`, `W/commercial/reclamations/nouvelle.tsx` | Affaire créée, projet créé depuis elle et lié ; échec du lien rattrapable ; une réclamation se rattache à une affaire du client. |
| **13. Écrans crédit, validations, avis** | Simple | 7, 11 | Créés : `W/commercial/fiches/[id]/credit.tsx`, `W/commercial/validations/page.tsx`. Modifiés : `W/commercial/fiches/[id]/page.tsx` (ajout de la section), `web/src/components/notifications.tsx` (deux sources) | Avis dans la cloche, pastille du menu, circuits à l'écran. |

**Palier 5**

| Lot | Complexité | Dépend de | Fichiers | Critère de fin |
|---|---|---|---|---|
| **10. Carnet et recouvrement** : carnet HT (D16), prévisions, visibilité ; balance du jour (D14, D15), photos hebdomadaires, retours impayés et commentaires de suivi (`/api/commercial/impayes/{source}/{id}/suivi`, société contrôlée dans le point d'accès), règlements (écarter les effets non échus du « recouvré 7 jours » : ils sont rendus par le contrat des projets), alerte de plafond par société ; « dont effets » toujours nul en vente directe | Complexe | 2, 3, 4, 6, 9a | Créés : `C/Application/Carnet.cs`, `C/Application/BalanceAgee.cs`, `T/Commercial/CarnetTests.cs`, `T/Commercial/BalanceTests.cs`, `I/CommercialRecouvrementTests.cs`. Modifiés : `C/Endpoints/CarnetEndpoints.cs`, `C/Endpoints/RecouvrementEndpoints.cs`, `C/Application/PhotoBalanceHebdo.cs`. Lus sans modification : `C/Application/PiecesAffaires.cs` (injecté), `C/Domain/Pipeline.cs`, `C/Application/Portefeuille.cs`, `C/Application/Masquage.cs`, livraisons prévues du lot 6 (`LivraisonPrevue`), plafond par société (`ConditionsSociete.PlafondCredit`, lot 7) | Total de la balance = somme des `PieceOuverte` positives plus bons non facturés ; « dont impayés » jamais ajouté ; aucune cession. |

**Palier 6** (en parallèle)

| Lot | Complexité | Dépend de | Fichiers | Critère de fin |
|---|---|---|---|---|
| **9b. Tableau de bord et rapport Excel** | Complexe | 7, 8, 9a, 10 | Créés : `C/Application/RapportHebdo.cs`, `T/Commercial/RapportTests.cs`, `I/CommercialTableauDeBordTests.cs`. Modifiés : `C/Endpoints/TableauDeBordEndpoints.cs`, `C/Endpoints/RapportEndpoints.cs`. Lus sans modification : `C/Application/ChiffreAffaires.cs` et `Statistiques.cs` (9a), `C/Application/Carnet.cs` et `BalanceAgee.cs` (10), validations en attente (`ValidationsEndpoints.cs`, mêmes critères que `ATraiterEndpoints.cs`), réclamations (lot 8) | Indicateurs égaux à ceux des lots 9a et 10 ; rapport à deux onglets comme Accroch'. |
| **15a. Écrans objectifs et CA** | Simple | 9a | Créés : `W/commercial/objectifs/page.tsx` (et composants du dossier), `W/commercial/chiffre-affaires/page.tsx` (et composants du dossier). Routes du lot 9a (préfixes `/api/commercial/objectifs` et `/api/commercial/chiffre-affaires`, exactes dans `regles-lot-9a.md`), équipe et régions de `/api/commercial/parametres/referentiels` | Chiffres égaux à l'API ; libellé « CA commercial HT ». |
| **15b. Écrans carnet et recouvrement** | Simple | 10 | Créés : `W/commercial/carnet/page.tsx` (et grille), `W/commercial/recouvrement/page.tsx` (et composants du dossier). Routes du lot 10 (préfixes `/api/commercial/carnet`, dont `/carnet/previsions`, et `/api/commercial/recouvrement`, plus `/api/commercial/impayes/{source}/{id}/suivi` ; exactes dans `regles-lot-10.md`) ; montants par `formatDH` ; liens vers les fiches (`/commercial/fiches/{id}`) et les affaires (`/commercial/affaires/{id}`) | Grille des prévisions et balance sur téléphone en cartes. |

**Palier 7**

| Lot | Complexité | Dépend de | Fichiers | Critère de fin |
|---|---|---|---|---|
| **15c. Synthèse commerciale** | Simple | 9b | Créés : `W/commercial/page.tsx`, `W/tableau-de-bord/synthese-commerciale.tsx`. Modifié : `W/tableau-de-bord/page.tsx`. Routes du lot 9b (exactes dans `regles-lot-9b.md`) et `/api/commercial/a-traiter` ; cloche et pastille inchangées (lots 0 et 13) | Accueil du TC et de la direction commerciale. |
| **17. Données de démonstration et README** | Simple | tous les précédents | Modifiés : `scripts/donnees-demo.py`, `README.md`. À couvrir : prospects avec doublon par téléphone, fiche rattachée et réunie, ouverture de compte jouée jusqu'au code client et plafond accordé (noms des intervenants visibles), affaire concrétisée par un bon de livraison de projet, partenaires de types variés (libellés `typeLabel`) | Script rejoué sur base neuve sans erreur ; il échoue clairement si une fonction d'origine n'a pas ses droits commerciaux. |

**Ensuite** : **19. Arrêt d'Accroch'** (Simple, sur demande explicite, D19) : fichiers hors de ce dépôt (`docker-compose.progix.yml` du dépôt accroch, Caddy du serveur) ; aucun fichier de PROGIX. Le lot 18 (reprise d'Accroch') est abandonné (D9).

### 6.3 Lot 0, tel que livré (2026-12-13)

**Créés**

- `backend/src/Modules/Progix.Modules.Commercial/Progix.Modules.Commercial.csproj`, `CommercialModule.cs`
- `C/Domain/Constantes.cs`, `FicheCommerciale.cs`, `Referentiels.cs`, `Affaire.cs`, `Reclamation.cs`, `Credit.cs`, `Pilotage.cs`
- `C/Infrastructure/CommercialDbContext.cs`, `Migrations/20261213202630_Commercial.cs`, `.Designer.cs`, `CommercialDbContextModelSnapshot.cs`, `DonneesDeDepart.cs`, `Numerotation.cs`, `EntitesPiecesCommercial.cs`, `ReaffectationCommercial.cs`, `SuiviAffaires.cs` (journalise), `FichiersReclamation.cs`, `FichiersFiche.cs`
- `C/Application/Perimetre.cs`, `Masquage.cs`, `ServiceAvis.cs`, `Fiches.cs`, `EscaladeReclamations.cs` (vide), `RecalculAffaires.cs` (purge des avis), `PhotoBalanceHebdo.cs` (vide)
- `C/Endpoints/ATraiterEndpoints.cs`, `AvisEndpoints.cs` (faits) ; vides et branchés : `ProspectsEndpoints.cs`, `FichesEndpoints.cs`, `PrescripteursEndpoints.cs`, `AffairesEndpoints.cs`, `CreditEndpoints.cs`, `ValidationsEndpoints.cs`, `ReclamationsEndpoints.cs`, `ObjectifsEndpoints.cs`, `ChiffreAffairesEndpoints.cs`, `CarnetEndpoints.cs`, `RecouvrementEndpoints.cs`, `TableauDeBordEndpoints.cs`, `RapportEndpoints.cs`, `ParametresEndpoints.cs`
- `T/Commercial/SocleCommercialTests.cs`, `I/CommercialSocleTests.cs`
- `W/commercial/commun/libelles.ts`, `types.ts`, `coordonnee.tsx`

**Modifiés**

- `backend/Progix.sln`, `backend/src/Progix.Api/Program.cs`, `backend/src/Progix.Api/Progix.Api.csproj`, `T/Progix.Tests.csproj` (références Commercial et Identity)
- `backend/src/Progix.SharedKernel/Roles.cs` (cinq fonctions, agent commercial retiré), `Droits.cs` (version 9, groupe, matrice, `GroupesCompletes`), `Contracts.cs` (contrats de 2.4)
- `backend/src/Modules/Progix.Modules.Identity/Infrastructure/IdentitySeeder.cs` (fonctions proposées, bascule de l'agent commercial), `DroitsFonctions.cs` (complément des fonctions réglées à la main), `UtilisateursLookup.cs` (`EntitesImposeesAsync`), `Endpoints/CommerciauxEndpoints.cs` (technico-commercial)
- `backend/src/Modules/Progix.Modules.Projets/Endpoints/ProjetsEndpoints.cs` (une ligne : code de fonction du commercial inchangé)
- `T/Noyau/DroitsTests.cs` (groupe sans module hérité)
- `web/src/lib/nav.ts`, `web/src/lib/auth.tsx`, `W/layout.tsx`
- `scripts/donnees-demo.py` (agent commercial remplacé par technico-commercial), `README.md` (comptes)
- `docs/DECISIONS.md`, `docs/BUSINESS_RULES.md` (section 15), `docs/PROGRESS.md`, `docs/NEXT_STEPS.md`, `docs/PROPOSITION_BECOMAR.md` (note du 2026-12-12 remplacée), ce document

**Vérifié** : build sans erreur ni avertissement ; 668 tests unitaires et 30 tests d'intégration verts ; sur la base locale, passage en version 9 : comptes agent commercial devenus technico-commerciaux, fonction retirée supprimée, comptes de démonstration des cinq fonctions créés, fonction réglée à la main complétée ; `tsc`, `lint`, `build` du web propres.

### 6.4 Passes sur les fichiers gelés (Expert Bastion)

- **Entre les paliers 1 et 2** (commit `514200e`) : `ParFonctionsAsync`, `ActivitesAsync`, `ICategoriesArticlesLookup`, `supprime` et `restaure` à la suppression d'un brouillon de devis, `BaseDeTest.Substituer<T>`.
- **Entre les paliers 3 et 4** (2026-12-13) : migration du coordinateur `C/Infrastructure/Migrations/20261213220315_NomsValidateursEtDoublonProspect.cs` (index unique filtré sur `fiches.CleDoublon`, cinq colonnes `*ParNom`) ; `CommercialModule.cs` (`Rattachement`, `PiecesAffaires`) ; `Fiches.cs` ; `Contracts.cs` (`PartenaireLegal`, `LibellesTypesPartenaire`) ; `PartenairesLookup.cs`, `Partenaire.cs` ; `Facturation/Endpoints/LivraisonsEndpoints.cs` (`livre`) ; `Negoce/Application/CommercialNegoce.cs` (`DevisDuClientAsync`) ; `C/Endpoints/AffairesEndpoints.cs` (besoins du lot 12) ; points d'accès Crédit, Validations, Fiches, Prospects, Prescripteurs ; écrans des lots 11 et 13, `partenaire-combo.tsx`, `notifications.tsx` ; `I/CommercialPasseFichiersGelesTests.cs`. Détail ligne par ligne : `docs/commercial/BESOINS_FICHIERS_GELES.md`. `AddScoped<ChiffreAffaires>()` reste à ajouter à la fusion du lot 9a (classe absente de l'arbre au moment de la passe).

## 7. Données de démonstration (lot 17, `scripts/donnees-demo.py`)

Partie `partie("Activité commerciale", commercial, demo)` avant le récapitulatif, par l'API, sans recréer ce qui existe :

- **Comptes** de 4.5 avec leur société ; contrôle que chaque fonction d'origine a ses droits commerciaux (échec clair sinon).
- **Paramètres** : six régions commerciales, équipe (région, initiales), quatre concurrents.
- **Prospects** : une trentaine, dont 12 importés d'un fichier « salon » généré (deux doublons volontaires), les autres par source et statut, avec coordonnées (vérifier le masquage).
- **Fiches des clients existants** : conditions par société (titulaire, région, code, plafond ; un client au-delà de son plafond chez une société et pas chez l'autre).
- **Rattachement** : un prospect rattaché à un nouveau partenaire, un autre bloqué par un ICE existant puis rattaché.
- **Affaires** : une vingtaine sur les deux sociétés et les trois TC, à tous les statuts ; liées à des projets (devis validé, BL couvrant toutes les dalles), à des devis et commandes de vente, dont **une commande sans devis** ; **un devis validé puis rejeté** sur une affaire accrochée (recul) ; quatre ratées ; comptes rendus et prochaines actions (deux en retard) ; une affaire accrochée sans pièce (« estimé, à relier »).
- **Cession** : un projet APT d'une autre activité livré, pour prouver l'absence de double compte au carnet, au CA et à la balance.
- **Finances** : une ancienne facture d'acompte, un avoir partiel et un avoir total, un chèque retourné en vente directe, un retour régularisé.
- **Crédit client** : une ouverture à chaque étape, trois demandes de plafond.
- **Réclamations** : six, dont une hors délai, une renvoyée en traitement, une traitée par un responsable sans droit commercial.
- **Pilotage** : objectifs par commercial et société, CA prévu, CA historique de deux années pour cinq clients.
- **Contrôles** : `salma.rami` (APT) ne voit aucune affaire BBR ; `omar.bennani` reçoit des coordonnées nulles.

## 8. Décisions du métier

Les 20 décisions de la revue (section 8) ont été **validées par Yassine le 2026-12-13**, telles que recommandées. Texte complet : DECISIONS.md (une ligne par décision, 2026-12-13) ; règles qui en découlent : BUSINESS_RULES.md, section 15.

| # | Décision retenue |
|---|---|
| D1 | CA commercial HT net d'avoirs, post-tension et ventes directes additionnées avec détail par activité, avoir à sa date ; libellé « CA commercial HT » distinct du « CA facturé TTC ». |
| D2 | Attribution : commercial de l'affaire, sinon du projet, sinon titulaire à la date de facture, sinon « Non affecté » ; le lien aligne le commercial du projet. |
| D3 | Client à la fin de l'ouverture de compte ou dès la première facture ; alerte sans blocage. |
| D4 | Statuts automatiques vers l'avant ; recul vers « négociation » avec activité et avis ; jamais « ratée » d'office. |
| D5 | Plafond : alerte seulement. |
| D6 | Une seule fonction de vente, le technico-commercial ; l'agent commercial est retiré (fait au lot 0). |
| D7 | TC limités à leur société sauf exception ; objectif par commercial et par société. |
| D8 | Technicien d'étude = ingénieur ; l'ingénieur crée projet et devis sur demande d'étude ; le TC voit numéro, état, montant et PDF du devis signé. |
| D9 | CA historique importé une fois ; pas de reprise d'Accroch' (à confirmer d'un mot par le client). |
| D10 | Régions commerciales distinctes des régions de chantier. |
| D11 | Plus de 48 h = 5 jours, réglable ; départ à l'enregistrement. |
| D12 | Maître d'ouvrage parmi tous les partenaires ; type non exclusif. |
| D13 | Plafond, assurance, code client, conditions et titulaire par société. |
| D14 | Âge depuis la date de facture, colonne « échu » ; balance du jour et photo hebdomadaire. |
| D15 | Régularisation constatée ; commentaire de suivi ; « dont impayés ». |
| D16 | Accrochée sans pièce comptée pour son CA estimé ; concrétisée quand toutes les zones ont leur bon ou toute la commande est livrée. |
| D17 | Services des réclamations réglables et rattachés à des fonctions ; responsable désigné sans autre droit. |
| D18 | Cessions entre sociétés exclues des vues commerciales. |
| D19 | Arrêt d'Accroch' à la mise en service, lecture seule un mois, puis retrait (lot 19). |
| D20 | Comptes et fonctions au directeur et au chef de projet ; le directeur commercial règle région, initiales et statistiques. |

Point restant à confirmer d'un mot par le client : Accroch' n'a pas servi en réel (D9).
