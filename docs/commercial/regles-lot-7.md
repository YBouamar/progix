# Lot 7 : Crédit client, API (règles et constats)

Activité commerciale, palier 3. Points d'accès : `/api/commercial/ouvertures` (liste d'une fiche, détail, demande, `{id}/traiter`), `/api/commercial/plafonds` (liste d'une fiche, détail, demande, `{id}/avis`, `{id}/decision`), `/api/commercial/credit` (`options`, `fiches/{ficheId}` : synthèse par société pour l'écran de la fiche) et `/api/commercial/validations` (à traiter et mes demandes). Logique : `Domain/Circuits.cs` (`CircuitOuverture`, `CircuitPlafond`, sans accès aux données), points d'accès dans `Endpoints/CreditEndpoints.cs` et `Endpoints/ValidationsEndpoints.cs`, pièces dans `Infrastructure/FichiersFiche.cs`.

## Règles codées

**Droits** : chaque étape se juge par sa fonctionnalité, jamais par le droit sur les fiches.

| Action | Droit |
|---|---|
| Demander une ouverture ou un plafond | écrire sur la fiche (`com_tiers` en modification, ou `com_prospects` pour un prospect), fiche visible (le technico-commercial seulement chez la société dont il est titulaire), société visible par le compte |
| Validation du manager commercial | `com_ouverture_validation` |
| Revue de la direction des ressources | `com_ouverture_revue` |
| Saisie du code client | `com_ouverture_saisie` (la comptabilité client n'a que la consultation des fiches) |
| Avis sur un plafond | `com_plafond_avis` |
| Décision sur un plafond | `com_plafond_decision` |

Le directeur a tout (accès complet), comme dans le reste du module. Une demande de l'autre société d'un compte limité est inexistante (404) ; une demande pour l'autre société est refusée (403, message commun).

**Ouverture de compte** (par fiche et par société, D3 et D13) :

- Demandée sur une fiche qui a au moins le registre de commerce et l'identifiant fiscal : sur la fiche du prospect, ou, après rattachement, sur la fiche du partenaire (contrat `LegalAsync`, lu dans `Identifiants` faute d'un champ dédié). Refus 409 qui nomme ce qui manque, avant tout rattachement.
- La demande est un déclencheur de rattachement (BUSINESS_RULES 15) : une fiche non rattachée passe par `Rattachement.RattacherAsync` (partenaire créé ou retrouvé par ICE ou CIN, sans doublon). Doublon probable : 409 `confirmable` avec `partenaires`, comme `POST /fiches/{id}/rattacher` (champs `partenaireId`, `type`, `malgreDoublonsProbables` acceptés). Si le partenaire avait déjà sa fiche, la demande se fait sur la fiche finale.
- Une demande à la fois par société : refus si une demande est en cours ou si le compte est déjà ouvert chez la société. Une demande refusée se refait sur la même ligne (index unique fiche et société) : retour à la validation du manager, traces des étapes effacées, commentaire remplacé.
- Étapes : validation du manager commercial, revue de la direction des ressources, saisie du code client. Refus avec motif obligatoire à chaque étape (le motif devient le commentaire de la demande), demandeur et commercial titulaire de la société avertis.
- Fin : le code client (majuscules, 40 caractères au plus) est unique par société (409 qui nomme l'autre client) ; il est écrit dans les conditions de la société avec `CompteOuvertLe`, la fiche passe cliente par `Rattachement.PasserClient` (D3, qualification « qualifié »), trace « Compte client ouvert chez X, code Y. ». Plus aucune alerte « facturé sans ouverture » pour cette société (règle du lot 5).
- L'ouverture ne bloque rien (D3).

**Demande de plafond** (par fiche et par société, D5 et D13) :

- Une demande à la fois par société. Montant strictement positif, deux décimales au plus, 999 999 999 999 au plus ; garantie parmi caution bancaire, hypothèque, caution et hypothèque, assurance crédit (Coface), nantissement du fonds de commerce, aucune ; modalité 200 caractères, détail de garantie 500 (effacé sans garantie), motif 1000. Le plafond actuel de la société est recopié sur la demande.
- Avis du directeur commercial : favorable ou défavorable (la demande part à la direction générale avec l'avis) ou refus direct (la demande est refusée, demandeur averti). Avis obligatoire. Une demande faite par une personne qui a elle-même le droit d'avis porte son avis d'office (favorable, « Demande présentée par le directeur commercial. ») et part directement à la décision.
- Décision de la direction générale : accorder (montant accordé obligatoire, modalité et conditions facultatives) ou refuser (conditions ou motif facultatifs). Accordé : le montant et la modalité deviennent le plafond de la société (`PlafondCredit`, `PlafondModalite`), conditions créées si besoin. Demandeur et auteur de l'avis avertis.
- Le plafond ne bloque rien (D5). Il alimente l'alerte de plafond du lot 10.

**Avis** (`ServiceAvis`, genre « à valider » pour une action attendue, « affecté » pour une information ; un compte limité n'est pas averti pour l'autre société) :

| Événement | Destinataires |
|---|---|
| Ouverture demandée | détenteurs de `com_ouverture_validation` |
| Étape validée | détenteurs du droit de l'étape suivante |
| Ouverture refusée, compte ouvert | demandeur et commercial titulaire chez la société |
| Plafond demandé | détenteurs de `com_plafond_avis` (de `com_plafond_decision` si l'avis est d'office) |
| Avis rendu | détenteurs de `com_plafond_decision` ; refus direct : demandeur |
| Décision | demandeur et auteur de l'avis |

Chaque événement laisse une trace dans la chronologie de la fiche (avec le commentaire ou le motif).

**Validations** (`GET /api/commercial/validations`) : `aTraiter` (ouvertures à l'étape de la personne, plafonds à son avis ou à sa décision, mêmes critères que les chiffres du menu `a-traiter`) et `mesDemandes` (demandes en cours dont elle est l'auteur). Un compte limité ne voit que sa société. Aucune coordonnée de client dans ces listes.

**Pièces de la fiche** (`FichiersFiche`, contexte `commercial_fiche`, catégories `ouverture_compte` et `plafond`, cible = la fiche) : qui écrit sur la fiche dépose (le technico-commercial dans son portefeuille) ; qui traite une étape (validation, revue, saisie, avis, décision) dépose sur la catégorie correspondante, sans droit de modifier la fiche, tant qu'une demande de cette catégorie est en cours chez une société visible. La liste des fichiers doit être demandée avec la catégorie pour que `peutDeposer` soit juste pour ces personnes.

## Constats et points pour le coordinateur

- Le contrat `PartenaireLegal` ne donne l'identifiant fiscal que dans la chaîne `Identifiants` (« ICE x · RC y · IF z · Patente w »), que le lot lit par préfixe. Un champ dédié (ou `Manques` étendu) serait plus propre au prochain passage sur `Contracts.cs`.
- Les demandes portent le nom du demandeur (`DemandeParNom`, `DemandeurNom`) mais pas ceux des autres intervenants (identifiants et dates seulement) : l'écran lit leurs noms dans la chronologie de la fiche. Ajouter des noms demanderait une migration.
- Le droit d'avis d'office se juge sur `com_plafond_avis` et non sur la fonction : le directeur (accès complet) qui demande passe lui aussi directement à la décision.
- Pas d'annulation d'une demande par son auteur (absente d'Accroch').
- Un plafond peut être demandé sur une fiche non cliente (comme dans Accroch, qui ne contrôlait pas le statut) : la demande peut accompagner une ouverture de compte en cours.
- `Rattachement` est construit à la main dans le point d'accès (comme au lot 5), faute d'enregistrement dans `CommercialModule` (fichier gelé).
- Aucune migration, aucun fichier gelé touché.
