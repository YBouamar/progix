# Lot 9b : tableau de bord commercial et rapport hebdomadaire, API (règles et constats)

Activité commerciale, palier 6, développé le 2026-12-13 par Expert Topaze. Points d'accès `/api/commercial/tableau-de-bord`, `/api/commercial/rapport` et `/api/commercial/rapport.xlsx` ; logique : `Application/RapportHebdo.cs`. Aucun écran (lot 15c). À fusionner par le coordinateur dans BUSINESS_RULES 15 et PROGRESS.md.

## Fichiers

- Créés : `backend/src/Modules/Progix.Modules.Commercial/Application/RapportHebdo.cs`, `backend/tests/Progix.Tests/Commercial/RapportTests.cs` (10 cas), `backend/tests/Progix.IntegrationTests/CommercialTableauDeBordTests.cs` (3 tests).
- Modifiés : `Endpoints/TableauDeBordEndpoints.cs`, `Endpoints/RapportEndpoints.cs`.
- Lus sans modification : `ChiffreAffaires` et `Statistiques` (9a), `Carnet` et `BalanceAgee` (10), injectés tels qu'enregistrés (`AddScoped`) ; `AffairesEndpoints.AffairesDuCarnet`, `RecouvrementEndpoints.Voit`, `ChiffreAffairesEndpoints.Societe` et `NomsEquipeAsync`, `CircuitOuverture`, `Perimetre`.
- Aucune migration, aucun fichier gelé touché.

## Points d'accès (exacts, pour le lot 15c)

| Route | Rôle | Condition |
|---|---|---|
| `GET /api/commercial/tableau-de-bord?entite` | Tableau de bord par fonction (blocs ci-dessous) | `com_tableau` ; compte limité : sa société |
| `GET /api/commercial/rapport?entite` | Contenu du rapport hebdomadaire en JSON (mêmes chiffres que le fichier) | `com_rapport`, pas une fonction limitée à son portefeuille |
| `GET /api/commercial/rapport.xlsx?entite` | Rapport hebdomadaire Excel `Rapport-SNN-AAAA.xlsx` | idem |

`entite` absent : les deux sociétés ; société inconnue : 409.

### Réponse de `/tableau-de-bord`

- `profil` : `direction` ou `portefeuille` (fonction limitée à ses affectations : le technico-commercial). `arreteAu`, `annee`, `mois`, `semaine` (ISO), `entite`, `peutRapport`, `peutCreerAffaire`.
- `chiffreAffaires` (`com_ca` ou `com_objectifs`, sinon nul) : `caMois`, `decadesMois` (3), `caAnnee`, `mensuel` (12). Égal à `/chiffre-affaires/realise` du mois et au `total` de `/objectifs`.
- `objectifs` (`com_objectifs`, sinon nul) : `equipe` (objectif, attendu, réalisé, écart, réalisation, gagnées, clôturées, conversion, CA du mois, prospects devenus clients, en cours), `commerciaux` (mêmes champs que `/objectifs`), `moi` (le technico-commercial : sa ligne ; nul pour la direction), `horsEquipe`, `nonAffecte`, `total`.
- `pipeline` (`com_affaires`, sinon nul) : `etapes` (contact à négociation : statut, libellé, nombre, CA estimé), `enCours`, `caEnCours`, `accrocheesMois`, `suiviesMois`, `sources` (affaires accrochées ou concrétisées clôturées dans l'année, par source, libellés de la liste `source`), `joursActions`, `actions` (8 au plus : affaire, client, commercial, action, date, `enRetard`).
- `carnet` (`com_carnet`, sinon nul) : `affaires`, `commande`, `livre`, `reste`, `estimeARelier` (nombre, montant), `caTroisMois` (du, au, montant, moyen mensuel), `visibilite`. Égal aux totaux de `/carnet`.
- `creances` (`com_recouvrement`, sinon nul) : `tranches` (code, libellé, montant), `total`, `plus60`, `echu`, `dontImpayes`, `dontEffets`, `blNonFactures`, `impayesEnCours`, `nombreImpayes`, `recouvre7j`, `effetsRecus7j`, `plafondsDepasses`. Égal aux indicateurs de `/recouvrement` (balance du jour).
- `reclamations` (toujours) : `horsDelai`, `enCours` (non clôturées), dans le périmètre des réclamations.
- `validations` (toujours) : `ouvertures`, `plafonds`, `total`, `valideur` (vrai si la personne a au moins un droit d'étape).

## Règles codées

**Aucun calcul parallèle** : le CA est lu par `ChiffreAffaires.LireAsync` puis `Visibles` (attribution D2, TC : son CA), les formules sont celles de `Statistiques` ; le carnet par `Carnet.LireAsync` sur les affaires de `AffairesDuCarnet` ; la balance par `BalanceAgee.LireAsync` et `ConditionsAsync`, filtrée par `RecouvrementEndpoints.Voit`. Les tests d'intégration comparent chaque chiffre du tableau de bord et les totaux du rapport aux réponses de `/chiffre-affaires/realise`, `/objectifs`, `/carnet`, `/recouvrement`, `/a-traiter` et `/affaires`, pour le directeur commercial (deux sociétés, BECOMAR, APT) et pour le technico-commercial.

**Tableau de bord par fonction** (Accroch' : direction ou TC) : chaque bloc n'est rendu qu'avec le droit de son écran (interprétation : le secrétariat voit le pipeline, les réclamations et les validations, pas le CA ni les créances). Le technico-commercial voit ses chiffres, ses affaires, ses clients (« Mon année », « Mes actions ») ; la direction toute l'équipe. Les services supports ne sont plus redirigés par le tableau de bord : leur page d'arrivée est réglée par fonction (lot 0).

**Indicateurs repris d'Accroch'** : accrochées du mois (accrochées ou concrétisées dont l'accroche tombe dans le mois) sur suivies du mois (en cours, ou clôturées dans le mois) ; sources des affaires gagnées clôturées dans l'année ; actions dont la prochaine action est en retard ou tombe dans le délai réglé (`jours_actions`, 7 jours au départ ; Accroch' : 7 jours fixes), triées par date.

**Validations et réclamations** : mêmes critères que `/a-traiter` (ouvertures à l'étape de la personne, plafonds à son avis ou à sa décision ; réclamations en traitement à l'échéance dépassée de son périmètre). Avec `entite=`, ces compteurs sont aussi filtrés par la société choisie (interprétation ; sans société, ils égalent la pastille du menu).

**Rapport hebdomadaire** (« Rapport global » d'Accroch') : titre `Rapport SNN-AAAA` (semaine ISO), montants en DH ; onglet **Rapport global** à trois blocs avec une ligne de total (formules Excel) :

1. **Chiffre d'affaires commercial HT** : CA du mois en cours, cumul annuel, objectif annuel à ce jour (attendu à date), taux de réalisation (réalisé ÷ attendu, comme le lot 9a ; Accroch' affichait réalisé ÷ attendu − 1), nombre de clients facturés dans l'année, objectif annuel.
2. **Affaires** : affaires prospectées (créées dans l'année), accrochées (accroche dans l'année), taux de transformation (accrochées ÷ prospectées, formule d'Accroch', distincte du taux de conversion), carnet de commandes HT (reste à livrer), carnet en mois de CA (`Carnet.Visibilite` sur le CA du commercial des trois derniers mois complets).
3. **Recouvrement** (balance du jour, TTC) : factures à plus de 40 jours (tranches à partir de « 40 à 60 j »), à plus de 60 jours, impayés (retours non régularisés), recouvrement de la semaine (« recouvré 7 jours » du lot 10), total des créances impayés compris (= total de la balance : les impayés y sont déjà, D15, jamais ajoutés).

Une ligne par **commercial suivi** (mêmes règles que `/objectifs` : équipe présente dans les statistiques, objectifs), dans l'ordre alphabétique, puis **« Autres et non affecté »** (CA d'autres personnes et « Non affecté », affaires d'autres commerciaux) ou **« Sans commercial ou hors équipe »** (balance) quand elle porte un chiffre : chaque total du rapport égale le total de son écran (interprétation : Accroch' ne listait que les TC et ses totaux ne retombaient pas sur ceux des écrans). La balance est rangée par titulaire du client chez la société, comme `/recouvrement`.

Onglet **Affaires en cours** (contact à négociation) : TC, code, société, client, projet, ville, CA estimé HT, statut, prochaine action, prévue le ; trié par commercial puis par date de création ; en-tête figé et filtre automatique. Colonne « Société » ajoutée (deux sociétés).

Le rapport est lu avec le périmètre de la personne (direction : tout ; compte limité : sa société).

## Constats et points pour le coordinateur

1. **Calcul des commerciaux suivis dupliqué** : la sélection des commerciaux suivis et la composition des chiffres par commercial sont écrites dans le lambda de `ObjectifsEndpoints` (lot 9a, hors de ma liste). `RapportHebdo.SuiviAsync` les reprend ligne pour ligne (mêmes formules `Statistiques`) ; l'égalité est vérifiée par test d'intégration. Au prochain passage, faire appeler `RapportHebdo.SuiviAsync` (ou une méthode déplacée dans `Statistiques`/`ChiffreAffaires`) par `ObjectifsEndpoints` supprimerait la copie.
2. `RapportHebdo` lit trois helpers internes de points d'accès (`AffairesEndpoints.AffairesDuCarnet`, `RecouvrementEndpoints.Voit`, `ChiffreAffairesEndpoints.NomsEquipeAsync`) pour garder exactement leurs filtres ; les déplacer dans `Perimetre` ou dans les services serait plus propre (fichiers gelés ou d'autres lots).
3. `RapportHebdo` est construit dans les points d'accès avec les services enregistrés ; un `AddScoped<RapportHebdo>()` dans `CommercialModule.cs` serait possible au prochain passage (non bloquant).
4. Le tableau de bord appelle les contrats du CA deux fois (année, trois derniers mois) et ceux des créances une fois : coût de trois écrans réunis, suffisant aujourd'hui (même remarque de volume qu'aux lots 2, 9a et 10).
5. **À confirmer par le métier** : ligne « Autres et non affecté » du rapport ; taux de réalisation en réalisé ÷ attendu (et non l'écart d'Accroch') ; compteurs de validations filtrés par la société choisie.
6. Aucun besoin bloquant dans un fichier gelé.
