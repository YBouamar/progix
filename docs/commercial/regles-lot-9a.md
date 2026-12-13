# Lot 9a : CA commercial, objectifs et statistiques, API (règles et constats)

Activité commerciale, palier 4, développé le 2026-12-13 par Expert Jaspe. Points d'accès `/api/commercial/chiffre-affaires` et `/api/commercial/objectifs` ; logique : `Application/ChiffreAffaires.cs` (lecture, attribution, suivi, lecture du fichier historique) et `Application/Statistiques.cs` (formules d'Accroch'). À fusionner par le coordinateur dans BUSINESS_RULES 15 et PROGRESS.md.

## Fichiers

- Créés : `backend/src/Modules/Progix.Modules.Commercial/Application/ChiffreAffaires.cs`, `Application/Statistiques.cs`, `backend/tests/Progix.Tests/Commercial/ChiffreAffairesTests.cs` (37 cas), `backend/tests/Progix.IntegrationTests/CommercialChiffreAffairesTests.cs` (5 tests).
- Modifiés : `Endpoints/ChiffreAffairesEndpoints.cs`, `Endpoints/ObjectifsEndpoints.cs`.
- Aucune migration (tables `objectifs`, `ca_prevu`, `ca_historique` du lot 0), aucun fichier gelé touché. `ImportProspects.Tableau` et `Normaliser` (lot 5) sont réutilisés en lecture, sans modification.

## Points d'accès

| Route | Rôle | Condition |
|---|---|---|
| `GET /chiffre-affaires/realise?annee&mois&entite&commercialId&nonAffecte` | CA du mois : total, décades, par commercial (« Non affecté » en dernier), par activité, par client et décade, et les pièces avec leur attribution | `com_ca` ; TC : son CA |
| `GET /chiffre-affaires/previsions?annee&mois&entite` ; `PUT /chiffre-affaires/previsions` | CA prévu par région et décade | lecture `com_ca` ; saisie `com_ca` M, par société ; pas le TC |
| `GET /chiffre-affaires/suivi?annee&mois&entite` | Réalisé, prévu, écart par région et décade, cumul du mois et de l'année | `com_ca`, pas le TC |
| `GET /chiffre-affaires/annuel?annee&entite` ; `GET /chiffre-affaires/export.xlsx` | CA par client et par société sur cinq ans (PROGIX plus historique), évolution | `com_ca` ; TC : son CA et l'historique de son portefeuille |
| `GET /chiffre-affaires/historique?entite&annee` | CA historique importé | `com_ca`, pas le TC |
| `POST /chiffre-affaires/historique` (fichier, entite, confirmer, remplacer) ; `GET /historique/trame.xlsx` ; `DELETE /historique/{id}` | Import (aperçu puis confirmation), trame, retrait d'une ligne | `com_ca` M, pas le TC |
| `GET /objectifs?annee&entite&commercialId` | Équipe et commerciaux : objectif, attendu à date, réalisé, écart, réalisation, conversion, en cours, prospects devenus clients, CA du mois ; détail d'un commercial (CA mensuel, entonnoir, motifs) | `com_objectifs` ; TC : lui seul |
| `PUT /objectifs` | Objectifs d'une année et d'une société | `com_objectifs` M, pas le TC |

« Pas le TC » : refus 403 pour une fonction limitée à son portefeuille (vues par région ou de toute la société). Un compte limité à une société ne lit que la sienne (`FiltreEntite`) et n'écrit que pour elle (`RefusPiece`).

## Règles codées

**CA commercial HT** (D1) : lignes de `IChiffreAffairesClients` des deux sources (post-tension et autres activités, ventes directes), net HT, avoir à sa date en négatif, facture annulée par avoir total comptée à sa date et compensée à celle de l'avoir (règle du lot 2), cessions déjà exclues par les contrats (D18). Décade : 1 à 10, 11 à 20, 21 à la fin. Détail par activité : libellé du Paramétrage, « Ventes directes » pour le négoce.

**Attribution** (D2, `ChiffreAffaires.Attribuer`), dans l'ordre :

1. affaire liée au projet de la pièce, sinon à la commande de vente, sinon au devis de vente d'origine de la commande (lu par `ICarnetVentes`) ; l'affaire ne compte que si elle est **de la société de la pièce et du même client** (interprétation : un projet dont le client a changé n'attribue plus par son affaire, comme au lot 6) ;
2. commercial du projet (`IProjetsLookup.ProjetsAsync`) : celui de la pièce, sinon le projet de la commande de vente ;
3. titulaire du client chez la société à la date de la pièce (`Portefeuille.TitulaireA` sur `historique_portefeuille`) ;
4. sinon « Non affecté ».

La somme par commercial, « Non affecté » compris, égale toujours le total (test unitaire et d'intégration). Le nom affiché est celui de l'équipe commerciale (paramètres), sinon celui porté par la pièce.

**Chiffres du technico-commercial** : il ne voit que les lignes qui lui sont attribuées (réalisé, CA par client, objectifs), quel que soit le client.

**CA prévu** (repris d'Accroch') : par région commerciale, société, mois et décade ; montant vide ou nul : retiré ; négatif refusé ; une région désactivée garde ses prévisions mais n'en reçoit pas de nouvelles ; sans société choisie, la lecture additionne les deux sociétés en lecture seule.

**Suivi** (repris d'Accroch') : réalisé, prévu et écart (réalisé ÷ prévu − 1) par région puis « Sans région » (affichée seulement avec du réalisé dans l'année) et total, pour les trois décades, le cumul du mois et le cumul de l'année jusqu'au mois inclus. Une décade pas encore commencée n'est pas comparée et son prévu n'entre pas dans les cumuls. **Région d'une ligne de CA** : celle des conditions du client chez la société de la pièce (règle d'Accroch' : région du client), pas celle du commercial.

**CA par client sur cinq ans** : une ligne par client et par société ; CA d'une année = CA commercial HT lu sur PROGIX **plus** le CA historique importé (le détail « dont historique » est rendu) ; évolution = dernière année ÷ année précédente − 1, nulle sans CA l'année précédente ; code client, région et titulaire actuels de la société. Export Excel des mêmes chiffres.

**Import du CA historique** (D9, remplace la saisie et l'import mensuels d'Accroch') :

- Fichier .xlsx ou .csv (5 Mo, 5000 montants au plus), titre possible avant l'en-tête. Deux présentations : une colonne par année (« CA 2023 », « 2024 », comme l'export) ou des colonnes « Année » et « Montant ». Société choisie à l'import (celle du compte par défaut).
- Client reconnu par son **code client de la société**, sinon par son **nom exact** (nom normalisé d'une fiche rattachée, puis d'un partenaire) ; un nom porté par plusieurs clients n'est pas reconnu. Fiche « société du groupe » refusée (D18).
- Montant vide ou nul ignoré ; illisible, négatif, année avant 1990 ou après l'année en cours : erreur de ligne. Plusieurs lignes du même client et de la même année s'additionnent.
- **Import unique** : un client et une année déjà importés sont ignorés (« déjà importé ») ; l'option « remplacer » les corrige. `DELETE /historique/{id}` retire une ligne importée par erreur.
- `confirmer` absent : aperçu seul. Avertissement quand PROGIX a déjà du CA facturé la même année pour ce client (les deux s'additionnent).
- `ImportePar` = nom de la personne.

**Objectifs** (D7) : un objectif annuel HT par commercial et par société ; la société est obligatoire à la saisie ; montant vide ou nul : retiré ; négatif refusé ; un nouvel objectif va à une personne active de qualité commercial, non limitée à l'autre société. Sans société choisie, la lecture additionne les objectifs des deux sociétés et le CA des deux.

**Commerciaux suivis** (interprétation) : les membres de l'équipe commerciale (paramètres, lot 16) « présents dans les statistiques » ; tant que l'équipe est vide, les personnes actives de qualité commercial ; plus toute personne ayant un objectif dans l'année. Pour une société donnée, une personne limitée à l'autre société n'est pas suivie (sauf objectif). Le CA des autres personnes et le « Non affecté » forment `horsEquipe` : réalisé de l'équipe + hors équipe = total.

**Formules** (Accroch', `Statistiques`) : attendu à date = objectif × part de l'année écoulée (année passée : tout ; à venir : rien) ; réalisation = réalisé ÷ attendu ; **taux de conversion des affaires** = accrochées et concrétisées ÷ clôturées (avec les ratées) dont la date de clôture tombe dans l'année ; affaires en cours = contact à négociation ; entonnoir = affaires créées dans l'année ayant atteint chaque étape (une ratée : contact, étude si début d'étude ou offre, devis remis si offre) avec le taux de passage et la part ; motifs = ratées clôturées dans l'année, libellés de la liste `motif_perte` ; prospects devenus clients = fiches passées client dans l'année, comptées pour leur titulaire chez la société ; CA du mois = mois en cours (décembre pour une année passée). Pourcentages arrondis à une décimale, 0 sans base.

## Constats et points pour le coordinateur

- `ChiffreAffaires` est construit à la demande par les points d'accès (module gelé) ; un `AddScoped<ChiffreAffaires>()` au prochain passage sur `CommercialModule.cs` permettrait aux lots 9b et 10 de l'injecter. Les lots 9b (tableau de bord, rapport) et 10 (visibilité du carnet : CA moyen des trois derniers mois complets) doivent lire le CA par `ChiffreAffaires.LireAsync` pour que leurs chiffres égalent ceux de 9a.
- Chaque lecture appelle les deux contrats sur la période, puis lit les liens, projets et historiques en une fois ; la facturation charge toutes ses factures à chaque appel (lot 2). Suffisant aujourd'hui ; à surveiller avec le volume (le CA sur cinq ans lit cinq années).
- **À confirmer par le métier** : (1) CA historique et CA facturé de la même année s'additionnent (avertissement à l'import) ; (2) région d'une vente = région du client chez la société, pas celle du commercial ; (3) liste des commerciaux suivis tirée de l'équipe ; (4) le directeur commercial et le manager, de qualité commercial, n'apparaissent dans les statistiques que s'ils sont dans l'équipe ou ont un objectif (ou tant que l'équipe est vide).
- Aucun besoin dans un fichier gelé.
