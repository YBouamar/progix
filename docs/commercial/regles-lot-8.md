# Règles du lot 8 : réclamations (API)

Implémentation : `Domain/CircuitReclamation.cs` (étapes, délais, champs obligatoires), `Endpoints/ReclamationsEndpoints.cs`, `Application/EscaladeReclamations.cs`, `Infrastructure/FichiersReclamation.cs`. Tests : `Progix.Tests/Commercial/ReclamationsTests.cs` (règles) et `Progix.IntegrationTests/CommercialReclamationsTests.cs` (API).

## Circuit

1. **Enregistrement** (étape « traitement » d'emblée, l'identification est le formulaire) : numéro `RCL-00001-2026` par société et par an, échéance, responsable désigné prévenu.
2. **Traitement** par le responsable désigné : type (corriger, indemniser, remplacer, autre avec précision), action menée (5 caractères au moins), date de vérification prévue (7 jours par défaut, réglable, jamais dans le passé). La réclamation passe en « vérification », la Qualité est prévenue.
3. **Vérification** par la Qualité (`com_reclamations_qualite`) : efficace, passage à l'analyse. Non efficace ou non effectué : commentaire obligatoire, retour en traitement, échéance recalculée avec le même délai, escalade remise à zéro, relance comptée, responsable prévenu.
4. **Analyse** par la Qualité : commentaire obligatoire, action corrective oui ou non ; avec une action corrective, le numéro de fiche progrès est obligatoire (ignoré sinon). La réclamation est clôturée ; l'auteur et le commercial titulaire du client chez la société sont prévenus.
5. **Réaffectation** par le détenteur de `com_reclamations_reaffectation` (directeur commercial), tant que la réclamation est en traitement : nouveau responsable (et service), délai facultatif, échéance recalculée, escalade remise à zéro, nouveau responsable prévenu.

## Délais (décision D11)

Échéance = date d'enregistrement plus le délai : 24 h, 48 h, « plus de 48 h » = 120 h (5 jours). Durées lues dans les paramètres `heures_h24`, `heures_h48`, `heures_plus_48h` ; paramètre absent ou invalide : valeur de départ. L'échéance repart du renvoi en traitement ou de la réaffectation.

## Escalade

Tâche `commercial-escalade-reclamations`, toutes les 15 minutes (Hangfire) : toute réclamation en traitement dont l'échéance est dépassée et dont `EscaladeLe` est vide est escaladée. L'escalade est prise par une mise à jour conditionnelle (deux exécutions simultanées n'avertissent qu'une fois). Avis aux détenteurs de `com_reclamations_reaffectation` et au responsable, une seule fois par échéance ; une nouvelle échéance dépassée (renvoi, réaffectation) escalade de nouveau.

## Services et responsables (décision D17)

La saisie choisit un service actif (table `services_reclamation`) et un responsable parmi les personnes actives dont la fonction est rattachée à ce service. Un responsable limité à l'autre société est refusé (il ne verrait pas la réclamation). Le responsable désigné voit sa réclamation, la traite et y dépose des pièces sans aucun droit `com_*` (périmètre : responsable ou auteur). Le directeur commercial (droit de réaffectation) peut aussi viser le traitement.

## Droits et société

- Saisie : `com_reclamations` en modification (secrétariat, technico-commercial, manager, directeur commercial, direction). Un technico-commercial limité à son portefeuille ne saisit que pour ses clients.
- Liste, fiche : périmètre de `Perimetre.Reclamations` ; une réclamation hors périmètre ou de l'autre société répond 404.
- Société de la réclamation : celle de l'affaire ou du projet liés, sinon celle choisie, sinon celle du compte. Un compte limité qui vise l'autre société reçoit le refus commun (`RefusEntite.MessagePiece`).
- Le client est une fiche au statut client ; un prospect est refusé. Un partenaire existant reçoit sa fiche à la première utilisation.

## Pièces jointes

Contexte `commercial_reclamation`. Dépôt et suppression : le responsable désigné, l'auteur, la Qualité, les personnes qui saisissent (portefeuille respecté pour un technico-commercial), dans la société de la réclamation. Une réclamation clôturée est figée.

## Points d'accès (`/api/commercial/reclamations`)

| Route | Rôle |
|---|---|
| `GET /` | Liste (`etape`, `retard`, `q`), indicateurs (ouvertes, hors délai, délai moyen, traitements efficaces), `peutSaisir`. Sans filtre : réclamations en cours. |
| `GET /options` | Services avec responsables, délais et heures, supports, origines, types de traitement, produits, natures. Réservé à qui saisit ou réaffecte. |
| `GET /{id}` | Fiche complète, droits d'action de la personne, chronologie du client liée à la réclamation. |
| `POST /` | Enregistrement (`ficheId` ou `partenaireId`). |
| `POST /{id}/traiter`, `/verifier`, `/analyser`, `/reaffecter` | Étapes du circuit. |

## Traces et avis

Chronologie du client (et de l'affaire liée) : enregistrement, traitement visé, renvoi en traitement, réaffectation, clôture. Avis (cloche du module) : création (responsable), traitement visé (Qualité), renvoi (responsable), clôture (auteur, commercial), escalade (réaffectation, responsable), réaffectation (nouveau responsable).
