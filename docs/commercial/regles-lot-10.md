# Lot 10 : carnet et recouvrement, API (règles et constats)

Activité commerciale, palier 5, développé le 2026-12-13 par Expert Opale. Points d'accès `/api/commercial/carnet`, `/api/commercial/recouvrement` et `/api/commercial/impayes` ; logique : `Application/Carnet.cs`, `Application/BalanceAgee.cs`, `Application/PhotoBalanceHebdo.cs` (tâche du lundi 5 h). À fusionner par le coordinateur dans BUSINESS_RULES 15 et PROGRESS.md.

## Fichiers

- Créés : `backend/src/Modules/Progix.Modules.Commercial/Application/Carnet.cs`, `Application/BalanceAgee.cs`, `backend/tests/Progix.Tests/Commercial/CarnetTests.cs` (11 cas), `backend/tests/Progix.Tests/Commercial/BalanceTests.cs` (20 cas), `backend/tests/Progix.IntegrationTests/CommercialRecouvrementTests.cs` (2 tests).
- Modifiés : `Endpoints/CarnetEndpoints.cs`, `Endpoints/RecouvrementEndpoints.cs`, `Application/PhotoBalanceHebdo.cs`.
- Lus sans modification : `PiecesAffaires` (injecté), `Pipeline`, `ChiffreAffaires.LireAsync` et `Visibles` (lot 9a), `AffairesEndpoints.AffairesDuCarnet` et `PeutPrevoir` (lot 6), `ChiffreAffairesEndpoints.Societe` et `NomsEquipeAsync`, `LivraisonPrevue`, `ConditionsSociete.PlafondCredit`.
- Aucune migration (tables `livraisons_prevues`, `photos_balance`, `suivis_impayes` du lot 0), aucun fichier gelé touché, aucun écran.

## Points d'accès

| Route | Rôle | Condition |
|---|---|---|
| `GET /carnet?entite&commercialId` | Affaires accrochées pas encore entièrement livrées : commandé, livré, reste HT, origine (`pieces` ou `estime`, `estimeARelier`), prévisions des six mois (`mois`, `previsions`), prévu au-delà, non planifié, totaux, CA des trois derniers mois complets et visibilité, commerciaux du filtre | `com_carnet` ; TC : ses affaires ; logistique et direction : toutes ; compte limité : sa société |
| `PUT /carnet/previsions` `{ lignes: [{ affaireId, annee, mois, montant }] }` | Prévisions de plusieurs affaires, tout ou rien ; rend `enregistrees`, `retirees` | `com_carnet` M ; TC : ses affaires (règles de `/affaires/{id}/livraisons-prevues`) |
| `GET /recouvrement?entite&commercialId&sansCommercial&situation&comparer` | Balance du jour, ou une photo (`situation=AAAA-MM-JJ`) ; `comparer=` ajoute le total de la photo de cette date (`totalCompare`) ; lignes, `parCommercial`, `totaux`, `indicateurs` (total, plus de 60 jours, échu, dont impayés, dont effets, impayés en cours, recouvré 7 jours, effets reçus, plafonds dépassés), `tranches` (codes et libellés) | `com_recouvrement` ; TC : clients dont il est titulaire chez la société |
| `GET /recouvrement/photos` | Dates des photos (104 au plus) | idem |
| `GET /recouvrement/impayes?entite&regularises` | Retours impayés des deux sources (non régularisés par défaut), nombre de suivis et dernier commentaire | idem |
| `GET /recouvrement/reglements?du&au&entite` | Règlements d'une période (sept jours par défaut, un an au plus), `compteDansRecouvre` par ligne | idem |
| `GET /recouvrement/clients/{partenaireId}?entite` | Pièces ouvertes d'un client pour la relance : factures avec âge, tranche, échéance, jours de retard, effets ; bons non facturés ; retours ; solde par société avec plafond | idem ; 404 hors portefeuille |
| `GET /impayes/{source}/{id}/suivi` | Retour impayé et ses commentaires | `com_recouvrement` ; 404 pour l'autre société ou hors portefeuille, source inconnue ou retour introuvable |
| `POST /impayes/{source}/{id}/suivi` `{ commentaire }` | Commentaire de suivi (2000 caractères) | `com_impayes_suivi` ; société contrôlée dans le point d'accès (`RefusPiece`, 403, réserve B3) |

`source` vaut `projets` ou `negoce` ; `id` est l'identifiant de l'encaissement (`RetourImpaye.EncaissementId`).

## Règles codées

**Carnet** (D16, `Carnet`) :

- Affaires au statut « accrochée » du périmètre du carnet. Commandé HT = net HT du devis validé de chaque projet lié + total HT de chaque commande de vente non annulée liée (une commande lue par le lien de son devis et par son propre lien compte une fois) ; livré HT = bons du projet au prix du devis (`ICarnetProjets.LivreHT`) + livré des commandes (`CommandeVenteResume.LivreHT`) ; reste = commandé − livré, jamais négatif. Mêmes pièces que le statut (lot 6) : seules comptent celles du client et de la société de l'affaire, d'un projet non supprimé.
- **Interprétation** : une affaire accrochée sans commande retenue (aucun lien, ou liens dont aucune pièce ne compte) vaut son CA estimé, livré nul, marquée « estimé, à relier ».
- Une affaire que ses pièces prouvent entièrement livrée (concrétisée, D16) sort du carnet même si le recalcul n'est pas encore passé ; le carnet ne recalcule pas les statuts (lecture seule).
- Prévisions : grille du mois en cours et des cinq suivants (Accroch') ; « prévu au-delà » pour les mois suivants ; **non planifié** = reste − prévisions du mois en cours et après, jamais négatif (interprétation) ; les prévisions des mois passés ne comptent plus. Saisie groupée : mêmes contrôles que le lot 6 (mois 1 à 12, années 2000 à 2100, montant positif, vide ou nul retire, affaire accrochée ou concrétisée, un mois saisi une fois par affaire).
- Visibilité = reste total ÷ (CA commercial HT des trois derniers mois complets ÷ 3), arrondie au dixième, nulle sans CA. Le CA est lu par `ChiffreAffaires.LireAsync` puis `Visibles` (TC : son CA attribué ; compte limité : sa société) et, pour un filtre de commercial, ses lignes attribuées : mêmes chiffres que le lot 9a.
- Cessions (D18) : contrats déjà filtrés ; une affaire dont le client est une fiche « société du groupe » est écartée en plus.

**Balance âgée** (D14, D15, `BalanceAgee`) :

- Balance du jour, lue dans `ICreancesClients` des deux sources ; une ligne par client et par société. Tranches d'Accroch' : moins de 20 j, 20 à 40, 40 à 60, 60 à 90, 90 à 120, 120 à 180, plus de 180 ; **chaque tranche commence à sa borne incluse** (20 jours : « 20 à 40 j » ; 180 jours : « plus de 180 j »).
- Âge = jours depuis la date de facture. **Échu** = reste des factures dont l'échéance est passée (échéance du jour même : pas échue ; sans échéance : pas échue).
- Reste négatif ramené à zéro (déjà exclu par les contrats). « Dont effets en portefeuille » = `EffetsEnPortefeuille`, plafonné au reste (toujours nul en vente directe, lot 3).
- Bons non facturés : colonne à part, hors tranches. **Total = tranches + bons non facturés** (critère du lot : somme des `PieceOuverte` positives).
- **« Dont impayés »** = montant des retours non régularisés du client chez la société, **plafonné au total de la ligne** (interprétation : un retour sur un paiement d'avance d'une dalle non facturée ne figure dans aucune tranche) ; jamais ajouté. Une ligne sans total ni règlement mais avec un retour non régularisé reste affichée (impayé compté, montant nul).
- Régularisation **constatée** par le contrat (D15), jamais marquée à la main ; le commentaire de suivi est libre, même après régularisation.
- Plafond : `PlafondCredit` des conditions **de la société** de la ligne ; alerte (`depassePlafond`) si un plafond positif est fixé et que le total le dépasse (D5, alerte seulement).
- Titulaire d'une ligne : commercial des conditions du client chez la société ; « Sans commercial » sinon.
- **Recouvré 7 jours** : règlements datés du jour J − 6 au jour J, **sans les effets reçus de la post-tension non échus** (pas encore encaissés), montrés à part (`effetsRecus7j`) ; un effet compte dès son échéance atteinte (`ReglementClient.Echeance`, passe finale du 2026-12-13). En vente directe, un effet compte (pas d'échéance, compté encaissé dès la saisie, lot 3).
- Cessions (D18) : contrats déjà filtrés ; fiches « société du groupe » écartées une seconde fois.

**Photo hebdomadaire** (D14, `PhotoBalanceHebdo`, lundi 5 h) : balance du jour des deux sociétés, lignes au total positif, avec le titulaire du moment ; reprise le même jour, elle remplace la précédente (transaction). Lue par `situation=` : un TC y voit les clients qu'il tenait à la date de la photo ; plafond et code client sont ceux d'aujourd'hui ; pas de recouvré ni d'impayés en cours sur une photo.

## Constats et points pour le coordinateur

1. **Effets non échus et recouvré** : `ReglementClient` ne porte pas l'échéance d'un effet. Tous les effets reçus de la post-tension sont donc écartés du « recouvré 7 jours » (un effet reçu cette semaine est presque toujours non échu). Pour être exact, ajouter `DateOnly? Echeance` à `ReglementClient` dans `Contracts.cs` (fichier gelé) et le remplir dans `CreancesFacturation` ; le lot 10 n'aurait qu'une ligne à changer (`BalanceAgee.CompteDansRecouvre`).
2. **Effet de remplacement non échu** (règle du lot 2, constatée par le test d'intégration) : tant qu'il n'est pas échu, la facture n'est pas soldée et le retour reste « non régularisé ». À confirmer par le métier (déjà signalé au lot 2).
3. `Carnet`, `BalanceAgee` sont construits à la demande par les points d'accès (module gelé) ; un `AddScoped` au prochain passage sur `CommercialModule.cs` permettrait au lot 9b de les injecter. `PhotoBalanceHebdo` est déjà enregistré : ses dépendances s'injectent par le constructeur.
4. Chaque lecture de la balance appelle les deux contrats en entier (toutes les pièces ouvertes, tous les retours) ; la facturation charge toutes ses factures (lot 2). Suffisant aujourd'hui, à surveiller avec le volume. Le suivi d'un impayé relit tous les retours de sa source pour en trouver un.
5. Lot 15b : montants par `formatDH` ; liens `/commercial/fiches/{ficheId}` (le `ficheId` est nul pour un client sans fiche commerciale) et `/commercial/affaires/{affaireId}` ; `previsions[i]` correspond à `mois[i]` ; `solde.tranches[i]` à `tranches[i]`.
6. Aucun besoin bloquant dans un fichier gelé.
