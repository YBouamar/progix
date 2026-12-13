# Cahier de recette PROGIX : module « Activité commerciale »

Version du 2026-12-13, revue et corrigée le 2026-12-14, branche `refonte-interface`. 128 cas. Ce cahier complète le cahier général (`docs/recette/CAHIER_RECETTE.md`) pour le module qui reprend Accroch'.

Références : spécification `docs/PROPOSITION_COMMERCIAL.md`, décisions D1 à D20 (`docs/DECISIONS.md`, 2026-12-13), règles `docs/BUSINESS_RULES.md` section 15, règles de chaque lot `docs/commercial/regles-lot-*.md` (citées « lot N »).

> **Validation CPT Atlas, 2026-12-14. Verdict : validé après corrections.**
>
> Revue indépendante du cahier contre BUSINESS_RULES 15, DECISIONS (D1 à D20), `docs/commercial/regles-lot-*.md`, et par sondage du code (`Droits.cs`, `nav.ts`, module `Progix.Modules.Commercial`, contrats du négoce et de la facturation, `scripts/donnees-demo.py`). Rien n'a été joué sur l'application : la revue est une lecture.
>
> Constat : la matrice des droits, les menus, les circuits, les formules et les noms des données de démonstration cités par le cahier sont conformes au code. Vingt cas portaient un attendu faux, injouable ou trop vague ; quatre cas manquaient.
>
> **Cas corrigés (20)**
>
> - COM-A07 : compte réel du technicien d'étude (yasmine.cherkaoui, affaire APT).
> - COM-B06 : le fichier compte 7 lignes, pas 6. COM-B11 : le prospect cité n'avait pas de téléphone à masquer (fiche du COM-B04 à la place).
> - COM-B15 : la réunion de fiches se jouait sur un client de démonstration (Marina Développement SA) et modifiait sa chronologie ; elle se joue maintenant entre deux fiches RECETTE B.
> - COM-C07, C08 : attendu à deux issues remplacé par la règle codée (qui affecte les ingénieurs lie le projet créé depuis la demande d'étude, le commercial est averti) ; le bandeau de reprise devient un KO pour ce compte.
> - COM-C14 : conseil de parcours (projet de service et bon d'intervention, qui comptent comme un bon de livraison) pour ne pas dépendre des onze étapes de la post-tension.
> - COM-C18 : les trois refus demandent trois tentatives distinctes (le projet de démonstration cité ne donnait que « autre client »).
> - COM-C19, C20 : le responsable de ventes directes ne voit pas les affaires ; il crée la pièce dans Ventes directes et le technico-commercial la lie.
> - COM-C22 : recherche ajoutée (client, projet, ville, numéro, prescripteur) et signal « sans réponse ».
> - COM-D17 : un technico-commercial ne crée pas de devis de vente ; scénario réécrit. COM-D19 : le refus 403 demande une fiche que le compte voit.
> - COM-E10 : un avis d'escalade par personne (chaque détenteur du droit de réaffectation et le responsable), pas « un seul avis ».
> - COM-F08 : la démonstration n'a pas de prévision sur le mois suivant ; rien à rétablir. COM-F13 : « client 0 » remplacé par son nom.
> - COM-F16 : les retours de démonstration sont dans les portefeuilles de karim.lahlou et rim.sqalli, pas d'omar.bennani ; contrôle de société ajouté (réserve B3).
> - COM-F18 : l'effet non échu n'apparaît que dans les 7 jours qui suivent le chargement des données. COM-F19 : préalable de la photo du lundi (sans photo : Bloqué, pas KO).
> - COM-F20 : blocs de la synthèse nommés un par un (reprise du tableau de bord d'Accroch').
>
> **Cas ajoutés (4)** : COM-C23 (affaire accrochée à la main sans pièce, « estimé, à relier », D16), COM-C24 (rejet d'un devis validé : retour à négociation, réserve L7), COM-C25 (devis rejeté d'office : aucun recul), COM-F23 (attribution du CA au titulaire, D2).
>
> **Couverture des réserves de la revue de spécification** : B1 CA (F01, F02, F03, F23), B2 cessions (F04, B16), B3 impayés (F13, F15, F16, F17, F18), B4 balance (F13, F14, F19), B6 droits et circuits (A01 à A15, D06 à D09, D20, E04, C04), B7 décisions par société (B12, B13, D08 à D10, D14, F06). B5 (découpage) ne relève pas de la recette.
>
> **Cohabitation des six parties** : jouable en même temps sur la même base, aux conditions ajoutées dans « Données créées et cohabitation des testeurs » (comptes partagés, réglages communs, chiffres qui bougent pendant la recette).
>
> **Non couvert par ce cahier, à savoir avant de conclure** : voir la dernière section. Quatre règles ne se vérifient pas à la main sur cette base et reposent sur les tests automatiques.

## Mode d'emploi

### Environnement

- Application : https://progixx.bacybrains.com, **après le déploiement** de la branche `refonte-interface`.
- Données : celles de `scripts/donnees-demo.py`, partie « Activité commerciale » comprise (équipe et six régions, une trentaine de prospects dont un import « salon », 23 affaires à tous les statuts, ouvertures de compte à chaque étape, demandes de plafond, réclamations à chaque étape, retours impayés, objectifs, CA prévu et CA historique). Vérifier avant de commencer que le menu Commercial > Affaires n'est pas vide.
- La réclamation « hors délai » de démonstration n'est hors délai que si le script a été lancé avec `DEMO_PSQL` ou depuis plus de 24 h (voir COM-E10).
- La photo de la balance se prend chaque lundi à 5 h (heure du serveur). Sur une base chargée après ce moment, aucune photo n'existe avant le lundi suivant : le responsable de la recette lance une fois la tâche `commercial-photo-balance` avant de commencer, sinon COM-F19 se note « Bloqué ».
- Le script de démonstration ne se relance pas pendant la recette, et la base ne se recharge pas entre deux parties.
- Deux tâches passent seules : escalade des réclamations toutes les 15 minutes, recalcul des affaires et passage client à 2 h. Un écart constaté le lendemain d'une saisie se rejoue avant d'être noté KO.

### Comptes

Identifiants seulement. Le mot de passe est communiqué à part par le responsable de la recette ; il n'est écrit nulle part dans ce cahier.

| Fonction | Identifiants | Société |
|---|---|---|
| Directeur (accès complet, décision des plafonds) | `directeur` | les deux |
| Directeur commercial | `directeur.commercial`, `nabil.fassi` | les deux |
| Manager commercial | `manager.commercial`, `hind.alami` | les deux |
| Technico-commercial | `technico.commercial`, `rim.sqalli` | les deux |
| Technico-commercial | `omar.bennani`, `karim.lahlou` | BECOMAR seulement |
| Technico-commercial | `salma.rami` | Africa PT seulement |
| Comptabilité client | `comptabilite.client`, `khadija.senhaji` | les deux |
| Secrétariat commercial | `secretariat.commercial` | les deux |
| Secrétariat commercial | `meryem.bouzid` | BECOMAR seulement |
| Responsable administratif (revue des ouvertures) | `responsable.administratif` | les deux |
| Responsable qualité | `responsable.qualite` | les deux |
| Responsable logistique | `responsable.logistique` | les deux |
| Responsable production (responsable désigné sans droit commercial) | `responsable.production` | les deux |
| Ingénieur en chef, ingénieurs (technicien d'étude) | `ingenieur.chef`, `ingenieur`, `yasmine.cherkaoui` | les deux |
| Chef de projet | `chef.projet` | les deux |
| Administrateur | `administrateur` | les deux |
| Responsable ventes directes | `responsable.ventes.directes` | les deux |

### Statuts

- `OK` : conforme au résultat attendu.
- `KO` : non conforme ; décrire l'écart dans Observations (message affiché, chiffre obtenu, capture).
- `Bloqué` : impossible à jouer ; dire pourquoi (cas préalable en échec, donnée absente).
- `Non testé`.

**Observations** : ce qui a été fait réellement, numéros créés (AFF, RCL, DEV, CMD, BL, FAC), montants relevés.

### Données créées et cohabitation des testeurs

- Toute donnée créée porte le préfixe **`RECETTE`** suivi de la lettre de la partie : « RECETTE B Béton Atlas », « RECETTE C Tour Anfa »... dans le nom, le projet ou la description.
- Les six parties se jouent **en même temps sur la même base**. Pour ne pas se gêner :
  - on ne modifie, n'annule ni ne clôt jamais une donnée d'une autre partie ;
  - les données de démonstration se **lisent** ; on ne les modifie que là où un cas le dit expressément (et on rétablit la valeur d'origine) ;
  - une seule partie touche chacun des réglages communs : fonctions et comptes (partie A, création seulement, aucune fonction existante modifiée), délais et services des réclamations (partie E), objectifs, CA prévu et CA historique (partie F) ;
  - les pièces de vente (projets, devis, commandes, bons, factures, paiements) ne se créent que pour des clients **RECETTE** de la partie, jamais pour un client de démonstration ;
  - les cas de cohérence de la partie F comparent deux écrans : les lire l'un après l'autre sans attendre ; en cas d'écart, relire une fois (une autre partie peut avoir émis une pièce entre les deux lectures).
- **Comptes partagés** (ajout CPT Atlas). Les mêmes comptes servent à plusieurs testeurs en même temps (omar.bennani : six parties ; nabil.fassi : cinq) :
  - personne ne change un mot de passe, une fonction ni la société d'un compte de démonstration ;
  - « Tout marquer comme lu » ne se joue que dans COM-D18, sur hind.alami ; ailleurs on ouvre seulement l'avis attendu, sans vider la cloche d'un compte partagé ;
  - un avis ou une ligne qui porte « RECETTE » suivi d'une autre lettre vient d'une autre partie : on l'ignore, on ne le traite pas.
- **Chiffres qui bougent pendant la recette** (ajout CPT Atlas). Aucun cas ne doit comparer un chiffre à un relevé fait plus tôt dans la journée :
  - la partie C crée des affaires, des devis validés et des bons : nombres et CA estimé du pipeline, carnet, visibilité, taux de conversion et « bons non facturés » de la balance changent ;
  - la partie D ouvre des demandes : pastille Validations et bloc « à traiter » de la synthèse changent ;
  - la partie E crée des réclamations : indicateurs, pastille « hors délai » et synthèse changent ;
  - la partie F émet une facture et des paiements (COM-F15 à F17) : CA du mois, balance et « recouvré 7 jours » de BBR changent ; elle modifie un instant l'objectif d'omar.bennani (COM-F06) et le titulaire de son client RECETTE (COM-F23).
  Les attendus chiffrés du cahier ne portent donc que sur des données que seule la partie concernée touche, ou sur l'égalité de deux écrans lus à la suite.
- **Réglages communs, une partie et une fenêtre courte** (ajout CPT Atlas) :
  - délais des réclamations (COM-E11) : modifiés puis rétablis en moins de deux minutes ; seule la partie E crée des réclamations ;
  - régions, équipe, listes, concurrents (COM-A16 à A19) : seulement des valeurs « RECETTE A », créées puis retirées ; une valeur « RECETTE A » vue dans un formulaire d'une autre partie ne se choisit pas ;
  - services de réclamation (COM-E12) : seulement « RECETTE E Service » ;
  - objectifs (COM-F06) : valeur d'origine rétablie dans le même cas ; les autres parties ne lisent aucun objectif chiffré ;
  - la présence dans les statistiques et la région des membres de démonstration ne se modifient dans aucune partie.
- **Numéros** : AFF et RCL sont attribués par société et par an, les autres parties en consomment en même temps ; aucun cas n'attend un numéro précis, seulement le format.
- **Ordre entre parties** : la partie B joue COM-B14 avant COM-B15 ; la partie C commence par son préalable ; les cas qui citent une donnée d'une autre partie (« s'il existe ») ont toujours une donnée de démonstration de repli.
- Sociétés : APT = Africa PT / MK4, BBR = BECOMAR. Monnaie : DH. CA commercial en HT ; balance et plafonds en TTC (réserve L9).

### Répartition conseillée

| Partie | Thème | Cas | Testeur |
|---|---|---|---|
| A | Fonctions, droits, masquage, sociétés, menus, paramètres commerciaux | 20 | 1 |
| B | Prospects, doublons, import, qualification, rattachement, fiches, portefeuille, prescripteurs | 21 | 2 |
| C | Affaires et pipeline, liens aux pièces, statuts automatiques | 25 | 3 |
| D | Crédit client : ouvertures de compte, plafonds, validations, cloche | 20 | 4 |
| E | Réclamations | 19 | 5 |
| F | CA, objectifs, carnet, recouvrement, tableau de bord, rapport, cohérence avec PROGIX | 23 | 6 (ou 5 avec E) |

---

## Partie A. Fonctions, droits, masquage, limitation par société, menus, paramètres commerciaux

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| COM-A01 | technico.commercial | Se connecter, observer la page d'arrivée et le menu. | Arrivée sur la Synthèse commerciale (`/commercial`), « Bonjour » et ses propres chiffres. Menu Commercial seulement : Synthèse commerciale, Prospects, Affaires, Carnet de commandes, Portefeuille clients, Réclamations, Recouvrement, Validations, Objectifs, CA commercial. Ni Projets, ni Devis, ni Paramètres commerciaux (spécification 4.1, D6). | | |
| COM-A02 | comptabilite.client, secretariat.commercial | Se connecter avec chacun. | Comptabilité client : arrivée sur Recouvrement (`/commercial/recouvrement`). Secrétariat : arrivée sur Réclamations (`/commercial/reclamations`). Chaque menu ne montre que les écrans de la matrice d'origine (spécification 4.4). | | |
| COM-A03 | manager.commercial, responsable.administratif, responsable.logistique, responsable.qualite, chef.projet | Se connecter avec chacun et relever les entrées commerciales du menu. | Manager : tout sauf Paramètres commerciaux. Responsable administratif : Synthèse, Portefeuille, Carnet (consultation), CA, Recouvrement, Validations. Logistique : Carnet (modifiable), Réclamations (consultation). Qualité : Réclamations seulement (entrée ouverte par `com_reclamations_qualite`). Chef de projet : consultation partout, Paramètres commerciaux modifiables. | | |
| COM-A04 | omar.bennani | Ouvrir par leur adresse `/commercial/parametres`, `/tresorerie`, puis dans CA commercial les onglets Prévisions, Suivi et Import historique. | Paramètres et trésorerie refusés ou absents. Les onglets Prévisions, Suivi et Import historique ne sont pas proposés ; appelés directement, l'API répond 403 (« pas le TC », lot 9a). | | |
| COM-A05 | omar.bennani puis manager.commercial | Ouvrir la fiche du prospect de démonstration « Bati Nord Promotion SARL » (portefeuille d'omar.bennani). Comparer avec manager.commercial. | Technico-commercial : téléphone et courriel affichés « Masqué ». Manager : valeurs lisibles. Le masquage est fait par le serveur (la réponse ne contient pas la valeur, `masquee: true`) (BUSINESS_RULES 15, Coordonnées). | | |
| COM-A06 | comptabilite.client, responsable.administratif, chef.projet, administrateur, secretariat.commercial | Ouvrir une fiche client avec coordonnées (Portefeuille clients) avec chacun. | Coordonnées lisibles pour ces cinq fonctions : le droit « Voir les téléphones et courriels » est élargi par rapport à Accroch' (réserve C2). | | |
| COM-A07 | yasmine.cherkaoui (ingénieur) | Ouvrir Commercial > Affaires, puis l'affaire de démonstration « Résidence du Domaine des Palmiers » (APT), dont elle est le technicien d'étude ; regarder le décideur, chercher le statut et la prochaine action. | Elle ne voit que les affaires dont elle est le technicien d'étude, sans aucun droit `com_*` ; coordonnées du décideur masquées ; seuls l'étude et l'offre et les comptes rendus sont modifiables, ni statut ni prochaine action (D8, lot 6). Ne rien enregistrer sur cette affaire de démonstration. | | |
| COM-A08 | salma.rami | Ouvrir les listes Affaires, Réclamations, Validations ; puis ouvrir par son adresse une affaire BBR (identifiant copié depuis nabil.fassi, ex. « Clinique Atlas Santé, blocs opératoires »). | Listes limitées à APT, aucun filtre de société proposé. Affaire BBR : introuvable (404), rien ne s'affiche (D7, `IEntitesPieces`). | | |
| COM-A09 | meryem.bouzid | Ouvrir le panneau de création d'un prospect (sans enregistrer). | La société est imposée à BECOMAR ; Africa PT n'est pas proposée. Aucune entrée Export dans Prospects. | | |
| COM-A10 | omar.bennani | Prospects : rechercher « Centrale du Béton Chaouia » (portefeuille de karim.lahlou). Copier son identifiant depuis karim.lahlou et ouvrir la fiche par son adresse. | Le prospect n'apparaît pas dans la liste ; la fiche est refusée ou introuvable : un technico-commercial ne voit que les fiches dont il est titulaire (Perimetre). | | |
| COM-A11 | directeur | Paramétrage > Fonctions et droits : créer « RECETTE A Consultation commerciale », sans toucher aux fonctions existantes. Regarder le groupe « Activité commerciale ». | Les 23 fonctionnalités `com_*` sont présentes et à « aucun » pour une fonction créée (spécification 4.1). | | |
| COM-A12 | directeur puis utilisateur RECETTE | Donner à la fonction COM-A11 `com_prospects` en consultation et `com_affaires` en consultation. Créer l'utilisateur `recette.a` (fonction COM-A11). Avec lui : ouvrir Prospects, tenter de créer un prospect et d'ouvrir le Recouvrement. | Listes consultables, coordonnées masquées ; création refusée ; Recouvrement absent du menu et refusé. | | |
| COM-A13 | directeur puis recette.a | Ajouter `com_coordonnees` à la fonction, sans que recette.a se reconnecte ; recharger la fiche du COM-A05. | Le droit s'applique tout de suite : coordonnées lisibles. | | |
| COM-A14 | nabil.fassi | Chercher Paramétrage > Utilisateurs et Fonctions et droits ; ouvrir Commercial > Paramètres commerciaux. | Comptes et fonctions inaccessibles (D20). Paramètres commerciaux accessibles et modifiables sans le droit `parametrage` (réserve C11, lot 16). | | |
| COM-A15 | manager.commercial, omar.bennani | Ouvrir `/commercial/parametres` ; puis, avec omar.bennani, ouvrir la création d'un prospect et la liste des sources. | Paramètres refusés pour les deux ; les listes (sources, segments, produits) restent proposées dans les formulaires (`/parametres/referentiels` ouvert à toute personne connectée, lot 16). | | |
| COM-A16 | nabil.fassi | Régions : créer « RECETTE A Région », puis « recette a région » ; changer l'ordre ; supprimer la région créée ; tenter de supprimer « Casablanca-Settat ». | Création ; doublon refusé (casse ignorée) ; ordre enregistré ; suppression de la région inutilisée ; région utilisée refusée en suppression, désactivation seule possible (D10, lot 16). Ne pas désactiver une région de démonstration. | | |
| COM-A17 | directeur puis nabil.fassi | Avec directeur, créer l'utilisateur `recette.tc` de fonction technico-commercial, limité à BBR. Avec nabil.fassi, Équipe : ajouter recette.tc (région « Fès-Meknès », initiales « rtc », hors statistiques) ; tenter d'ajouter `ingenieur`. | recette.tc rejoint l'équipe, initiales « RTC » ; ingénieur refusé (qualité commercial exigée, D20). Ne pas changer la présence dans les statistiques des membres de démonstration (partie F). | | |
| COM-A18 | nabil.fassi | Listes : ajouter la source « RECETTE A Source », la renommer « RECETTE A Source bis », puis la supprimer ; tenter de supprimer la source « Salon ». | Code calculé à la création et inchangé au renommage ; suppression de la valeur créée ; valeur utilisée : suppression refusée, désactivation proposée (lot 16). | | |
| COM-A19 | nabil.fassi | Concurrents : ajouter « RECETTE A Concurrent », puis le même nom en minuscules ; tenter de supprimer « Prefa Atlas Industries ». | Doublon refusé ; concurrent porté par une affaire ratée : suppression refusée (lot 16). Supprimer le concurrent RECETTE. | | |
| COM-A20 | directeur, puis technico.commercial sur téléphone (largeur 390 px) | Paramétrage > Fonctions et droits : chercher la fonction « Agent commercial ». Puis, sur téléphone : Prospects, Affaires (colonnes et liste), Recouvrement, Carnet. | Fonction retirée, `rim.sqalli` est technico-commercial (D6). Sur téléphone : listes en cartes, pas de défilement horizontal de la page, menu accessible. | | |

## Partie B. Prospects, doublons, import du salon, qualification, rattachement, fiches, portefeuille, prescripteurs

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| COM-B01 | secretariat.commercial | Prospects > Nouveau : « RECETTE B Béton Atlas », source Salon, segment BTP, ville Kénitra, contact, téléphone 0661 90 00 01, BBR, sans commercial. | Prospect créé, statut « Nouveau », titulaire « à affecter » (le secrétariat n'est pas commercial), trace « Prospect créé. » dans la chronologie (lot 5). | | |
| COM-B02 | omar.bennani | Créer « recette b beton-atlas » (casse, accent et ponctuation différents). | Refus : la fiche existante et son titulaire sont nommés, sans ouvrir la fiche (nom normalisé, lot 5). Aucun contournement. | | |
| COM-B03 | omar.bennani | Créer « RECETTE B Doublon ICE » avec l'ICE 002145698000047 (client Atlas Promotion Immobilière). | Refus non confirmable : le partenaire existant est proposé avec « Ouvrir sa fiche » ; pas de « Créer quand même » (BUSINESS_RULES 15, réserve L4). | | |
| COM-B04 | omar.bennani | Créer « RECETTE B Même téléphone » avec le téléphone 0522 48 15 60 (celui d'Atlas Promotion). | Doublon probable confirmable. Le partenaire n'est pas nommé à un compte sans `com_coordonnees` : « Un client ou partenaire de PROGIX (même téléphone) », sans bouton d'ouverture. « Créer quand même » crée le prospect. | | |
| COM-B05 | omar.bennani | Créer « RECETTE B Physique » avec seulement une CIN (RB900001), sans ICE ni RC, nom d'un seul mot « Recettebphysique ». Puis « Recetteb Physique ». | Premier refus « indiquez le prénom puis le nom » ; le second est créé en nature « physique » (lot 1, lot 5). | | |
| COM-B06 | secretariat.commercial | Import : préparer un CSV « ; » avec l'en-tête `Nom complet;Société;Téléphone WhatsApp;Email;Prestations;Saisi par;Remarque` (format de l'application salon), une ligne de titre au-dessus, et 7 lignes : 4 sociétés « RECETTE B Salon 1 » à « 4 », une ligne en double de « RECETTE B Salon 1 », une ligne « Bati Nord Promotion SARL », une ligne sans société (« Recette Particulier »). Source Salon, précision « Salon RECETTE », BBR. Choisir le fichier sans confirmer. | Aperçu seul, rien n'est écrit (vérifier la liste). Statuts : 4 « à créer », 1 particulier « à créer » (nom du contact pris comme nom), doublon dans le fichier et Bati Nord « déjà présent » (lot 5). | | |
| COM-B07 | secretariat.commercial | Confirmer l'import du COM-B06 ; ouvrir une fiche importée. | Lignes créées en une fois, doublons ignorés et listés, nombre de prospects non affectés affiché ; note « Importé depuis fichier (Salon RECETTE). » avec la remarque ; produits reconnus. | | |
| COM-B08 | karim.lahlou | Importer un fichier « RECETTE B Import TC » (2 lignes) dont la colonne « Saisi par » vaut « Omar Bennani ». | La colonne Commercial ne compte que pour qui a `com_portefeuille` : les deux prospects vont dans le portefeuille de karim.lahlou (lot 5). | | |
| COM-B09 | omar.bennani | Prendre « RECETTE B Même téléphone » (B04) : statut Nouveau → À qualifier → Qualifié → Abandonné. Revenir à la liste, puis filtre « tous ». | Note « Prospect : Nouveau → À qualifier. » à chaque changement ; un abandonné disparaît de la liste par défaut et revient avec le filtre « tous ». Remettre « Qualifié ». | | |
| COM-B10 | omar.bennani | Fiche B04 : ajouter un compte rendu de chaque type (appel, visite de chantier, rendez-vous, courriel, devis, relance, note) ; tenter une date future, puis un texte de plus de 4000 caractères. | Comptes rendus dans la chronologie ; « changement de statut » non proposé ; date future et texte trop long refusés (lot 5). | | |
| COM-B11 | omar.bennani | Fiche « RECETTE B Même téléphone » (COM-B04 : un téléphone, pas de courriel) : compléter le courriel ; puis tenter de modifier le téléphone affiché « Masqué » ; enregistrer la fiche après avoir changé la ville. | Courriel vide complété (il s'affiche ensuite « Masqué » pour ce compte) ; le téléphone existant ne se lit ni ne se remplace ; enregistrer la fiche ne l'efface pas : le vérifier avec manager.commercial, qui lit toujours 0522 48 15 60 (`Masquage.AEnregistrer`). | | |
| COM-B12 | nabil.fassi | Fiche COM-B01 : affecter karim.lahlou chez BBR avec une date d'effet passée, puis omar.bennani à la date du jour. Consulter l'historique. | Trace « Portefeuille BECOMAR : Omar Bennani (avant : Karim Lahlou). » ; historique daté (ligne close la veille) ; région du membre recopiée si absente (D13, lot 5). Avec omar.bennani : bouton d'affectation absent (`com_portefeuille`). | | |
| COM-B13 | omar.bennani | Fiche COM-B01 > Conditions BBR : saisir mode et délai de paiement ; tenter de changer la région et l'assurance crédit ; chercher le plafond et le code client. Tenter les conditions APT. | Mode et délai enregistrés ; région et assurance refusées (réservées à `com_portefeuille`) ; plafond et code client en lecture seule (circuits de la partie D) ; APT refusé (société hors de son compte) (lot 5, D13). | | |
| COM-B14 | omar.bennani | Prospect « RECETTE B Rattachement » (nouvel ICE de 15 chiffres, RC, IF) : Rattacher > Créer le partenaire depuis la fiche. | Partenaire créé, type « Client final » par défaut, nature morale ; nom de la fiche = nom du partenaire ; contact et identité légale du prospect vidés de la fiche commerciale, identité complémentaire gardée (lot 5, spécification 3.3). | | |
| COM-B15 | omar.bennani | Après COM-B14. Créer le prospect « RECETTE B Réunion » (BBR) avec l'ICE saisi au COM-B14 : refus attendu. Le créer sans ICE, y écrire un compte rendu, puis Rattacher > partenaire existant « RECETTE B Rattachement » (qui a déjà sa fiche). | Avec l'ICE : refus non confirmable qui propose le partenaire (comme COM-B03). Rattachement : la fiche est réunie à celle du partenaire (`reunie`), redirection vers la fiche finale, le compte rendu y figure, « RECETTE B Réunion » n'existe plus dans la liste des prospects, aucune deuxième fiche pour le partenaire (lot 5). Ne pas jouer ce cas sur un client de démonstration. | | |
| COM-B16 | omar.bennani puis nabil.fassi | Portefeuille clients : relever le nombre de clients. Avec nabil.fassi : relever, chercher « Africa PT » ; ouvrir un client sans fiche. | TC : ses fiches clientes seulement. Direction : tous les clients de PROGIX ; la fiche « société du groupe » n'apparaît pas (D18) ; un client sans fiche ouvre la sienne à la première ouverture. | | |
| COM-B17 | omar.bennani | Prospects > Nouveau : saisir le nom « Agdal Hôtellerie SA » (client tenu chez BBR par karim.lahlou) ; sur le partenaire proposé, « Ouvrir sa fiche ». | Refus 403 qui nomme le titulaire : la fiche n'entre pas dans le portefeuille d'omar (elle n'y entrerait que si personne ne la tenait chez BBR, lot 5). | | |
| COM-B18 | nabil.fassi | Ouvrir la fiche de « Logis Trans Maroc SARL » puis d'« Atlas Promotion Immobilière SARL ». | Statut client (passage d'office dès la première facture, D3) ; date « devenu client » ; alerte sans blocage « Facturé chez X sans ouverture de compte terminée » pour chaque société facturée sans compte ouvert. | | |
| COM-B19 | manager.commercial, puis omar.bennani et secretariat.commercial | Filtrer les prospects (source Salon), Exporter en Excel. Chercher le bouton avec les deux autres comptes. | Fichier Excel de la liste filtrée, une colonne de commercial par société, coordonnées lisibles (droit du manager). Export absent pour le TC et le secrétariat (réserve C12). | | |
| COM-B20 | manager.commercial, puis omar.bennani | Archiver « RECETTE B Salon 4 », vérifier le filtre « archivés », restaurer. Avec omar.bennani, chercher Archiver. | Archivage et restauration (`com_prospects` niveau suppression) ; bouton absent pour le TC. | | |
| COM-B21 | omar.bennani | Portefeuille > Prescripteurs : liste sans recherche ; créer l'architecte « RECETTE B Cabinet Archi » ; le recréer. | Sans texte : maîtres d'ouvrage, architectes, BET, BCT et partenaires cités dans une affaire, coordonnées masquées ; création ; doublon probable confirmable (D12, lot 5). | | |

## Partie C. Affaires : pipeline, statuts automatiques et recul, liens, demande d'étude, devis signé, livraisons prévues, clôture ratée

Préalable de la partie : omar.bennani crée et rattache (Rattacher > Créer le partenaire) les prospects « RECETTE C Promotion » et « RECETTE C Négoce » (BBR, ICE et RC neufs). Les pièces de projet suivent les parcours du cahier général (parties C et E).

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| COM-C01 | omar.bennani | Affaires > Nouvelle affaire : client « RECETTE C Promotion », projet « RECETTE C Tour Anfa », ville, surface, CA estimé 900 000, produits, source, maître d'ouvrage choisi parmi tous les partenaires, architecte « RECETTE B Cabinet Archi » s'il existe. | Numéro AFF-xxxxx-2026 attribué par le serveur, société BBR, commercial omar.bennani d'office, statut Contact ; le maître d'ouvrage peut être un partenaire de tout type (D12). | | |
| COM-C02 | karim.lahlou | Nouvelle affaire : chercher le client « Atlas Promotion Immobilière SARL » (tenu chez BBR par omar.bennani). Si un outil d'appel d'API est disponible, envoyer la création avec l'identifiant de sa fiche (copié depuis nabil.fassi). | Client non proposé ; création forcée refusée : un technico-commercial ne crée pas d'affaire sur le client d'un autre (lot 6, règle d'Accroch'). | | |
| COM-C03 | omar.bennani | Affaire C01 : passer En étude, puis Devis remis, puis Négociation. Chercher « Concrétisée ». | Début d'étude puis date d'offre fixés ; activité « changement de statut » à chaque fois ; Concrétisée n'est jamais proposée à la main (D16). | | |
| COM-C04 | omar.bennani puis yasmine.cherkaoui | Étude et offre : cocher plans reçus, optimisation, unité m², technicien yasmine.cherkaoui. Avec yasmine.cherkaoui : ouvrir Affaires, l'affaire, cocher l'étude parasismique, écrire un compte rendu ; chercher le statut et la prochaine action. | L'ingénieur ne voit que ses affaires ; il écrit étude et comptes rendus ; ni statut, ni prochaine action, ni changement de technicien (D8, lot 6). | | |
| COM-C05 | omar.bennani | Fixer une prochaine action à hier, puis consulter la liste ; la marquer faite. | Ligne « action en retard » en rouge dans la liste ; marquée faite, elle disparaît (lot 12). | | |
| COM-C06 | omar.bennani puis ingenieur.chef | « Demander l'étude » avec un commentaire. Avec ingenieur.chef (ou chef.projet) : cloche. | Date de demande affichée, trace dans la chronologie, statut inchangé ; avis « à valider » aux détenteurs de « Affecter les ingénieurs » avec le lien de création du projet (D8). | | |
| COM-C07 | ingenieur.chef | Suivre le lien de l'avis : panneau de projet prérempli (client, société, libellé, ville ; client et société imposés). Créer le projet « RECETTE C Tour Anfa ». Avec omar.bennani : cloche, puis l'affaire. | Projet créé et **lié d'office** à l'affaire : qui a « Affecter les ingénieurs » lie le projet qu'il crée depuis une demande d'étude ; le commercial reçoit un avis (BUSINESS_RULES 15, Affaires). Le bandeau de reprise « lien impossible » avec ce compte est un KO (il reste l'attendu pour une personne qui crée des projets sans ce droit, réserve L2). | | |
| COM-C08 | omar.bennani puis directeur | Ouvrir l'affaire C01 : bloc Pièces. Ouvrir la fiche du projet avec directeur. | Le projet du COM-C07 figure dans les pièces (lien tracé dans la chronologie). Commercial du projet = omar.bennani (D2). La fiche de l'affaire affiche la ville, la surface et les intervenants du projet, qui font foi (réserve L12). Si le COM-C07 est KO : lier le projet par « Lier une pièce existante » pour poursuivre, et le noter. | | |
| COM-C09 | ingenieur, chef.projet, puis omar.bennani | Créer le devis du projet C07, relecture, marquer envoyé. Ouvrir l'affaire. | Affaire passée d'office à « devis remis » (devis de projet envoyé, D4) ; chronologie citant le devis, auteur « PROGIX ». | | |
| COM-C10 | omar.bennani | Pendant que le devis est en brouillon puis envoyé : consulter le bloc Pièces de l'affaire. | Brouillons jamais montrés au TC ; numéro, version, état et montants HT et TTC visibles sans menu Devis (D8, lot 6). | | |
| COM-C11 | chef.projet puis omar.bennani | Valider le devis (validé par le client). Ouvrir l'affaire puis le Carnet. | Affaire « accrochée », date d'accroche = date de validation, prochaine action effacée ; au Carnet, commandé = net HT du devis, livré 0 (D4, D16). | | |
| COM-C12 | omar.bennani | Bloc Pièces : devis validé sans dépôt ; puis, après dépôt du devis signé et cacheté sur le devis (par chef.projet), télécharger. Ouvrir `/api/devis/{id}/pdf` dans le navigateur. | « Non déposé », puis téléchargement du fichier déposé ; `/api/devis/{id}/pdf` refusé au TC (D8). | | |
| COM-C13 | omar.bennani | Livraisons prévues : saisir trois mois en HT ; un montant négatif ; vider un mois. | Enregistrées et reprises au Carnet ; négatif refusé ; mois vidé retiré (lot 6). | | |
| COM-C14 | responsable.administratif puis omar.bennani | Émettre un bon pour une partie des dalles ou zones du devis validé, ouvrir l'affaire ; puis un bon pour les dalles restantes, rouvrir. Conseil : pour ne pas dérouler les étapes de la post-tension avant le premier bon, le projet du COM-C07 peut être un projet de service (inspection) à deux zones : le bon d'intervention compte comme un bon de livraison. | Bon partiel : l'affaire reste « accrochée », le Carnet montre le livré HT et le reste. Toutes les dalles ou zones commandées portées par un bon : « concrétisée » d'office (au plus tard à l'ouverture de l'affaire), sortie du Carnet. Le critère est le nombre de dalles livrées, pas le montant (D16). | | |
| COM-C15 | omar.bennani, ingenieur, chef.projet | Seconde affaire « RECETTE C Villa Bouznika » sur le même client, projet et devis validé (accrochée). Créer une nouvelle version du devis validé ; ouvrir l'affaire et la cloche. | Retour à « négociation », activité tracée, avis « alerte » au commercial ; jamais « ratée » (D4). | | |
| COM-C16 | ingenieur puis omar.bennani | Supprimer le brouillon v2 du COM-C15 (la v1 reprend son état). Ouvrir l'affaire. | De nouveau « accrochée » (événements `supprime` puis `restaure`, critère du lot 6). | | |
| COM-C17 | omar.bennani | Affaire C15 accrochée : tenter de choisir « négociation » à la main, puis chercher « Clore comme ratée ». | Statuts incohérents non proposés ; l'écran explique qu'il faut rejeter le devis ou annuler la commande d'abord (lot 6, `RefusManuel`). | | |
| COM-C18 | omar.bennani | Après COM-C15. Affaire C01 : Lier une pièce existante, observer les candidats. Puis trois tentatives par l'API ou par identifiant copié : (1) sur l'affaire « RECETTE C Villa Bouznika », lier le projet du COM-C07, déjà lié à C01 ; (2) sur C01, lier le projet de démonstration « Clinique Atlas Santé » ; (3) sur C01, lier un projet APT. Sans outil d'appel d'API : se limiter aux candidats proposés et noter (2) et (3) « Non testé ». | Candidats limités aux pièces du client et de la société de l'affaire, pas encore liées. Refus : (1) pièce déjà liée, l'affaire C01 est nommée ; (2) pièce d'un autre client ; (3) « une affaire ne lie que les pièces de sa société » (lot 6). | | |
| COM-C19 | omar.bennani puis responsable.ventes.directes | omar.bennani crée l'affaire « RECETTE C Hourdis » sur « RECETTE C Négoce ». responsable.ventes.directes, qui ne voit pas les affaires, crée dans Ventes directes un devis pour ce client (BBR). omar.bennani le lie (Lier une pièce existante > devis de vente). Le devis est signé ; rouvrir l'affaire. La commande est créée depuis le devis ; rouvrir. Toute la commande est livrée ; rouvrir. | Le devis non signé lié ne change pas le statut. Devis signé : « devis remis » ; commande : « accrochée », commandé HT au Carnet ; commande entièrement livrée : « concrétisée » (D4, D16, réserve L5). La commande issue du devis lié est lue d'office, sans second lien. | | |
| COM-C20 | responsable.ventes.directes puis omar.bennani | omar.bennani crée l'affaire « RECETTE C Pavés » sur « RECETTE C Négoce ». responsable.ventes.directes crée une commande de vente **sans devis** pour ce client ; omar.bennani la lie. Puis la commande est annulée (motif « RECETTE C ») ; ouvrir l'affaire et la cloche. | Commande sans devis proposée parmi les candidats et liée : « accrochée » (réserve L6). Après annulation : retour à « négociation », activité tracée, avis « alerte » au commercial ; jamais « ratée » (D4). | | |
| COM-C21 | omar.bennani | Affaire « RECETTE C Perdue » : Clore comme ratée sans motif ; puis motif « Prix », concurrent saisi « RECETTE C Concurrent » (nouveau), produit perdu, justificatif. Rouvrir ensuite en « contact ». | Motif obligatoire ; concurrent créé à la volée (visible dans Paramètres commerciaux) ; date de clôture du jour ; trace « Affaire ratée, retenue par ... » ; réouverture possible, perte gardée (lot 6). | | |
| COM-C22 | nabil.fassi puis salma.rami | Colonnes du pipeline : relever nombre et CA estimé par colonne ; filtres commercial, source, société ; recherche par client, projet, ville, numéro d'affaire et prescripteur ; repérer en liste « Tour de bureaux Bati Nord » (action en retard) et « Villa Amrani, Rabat » (devis remis). En dernier : changer le commercial de l'affaire C01 vers karim.lahlou. Avec salma.rami : vue colonnes. | Colonnes Contact, En étude, Devis remis, Négociation, Accrochée ou concrétisée (pastille sur les concrétisées), Ratée ; totaux du serveur, cohérents avec les filtres ; la recherche trouve sur chacun des cinq critères ; action en retard en rouge, devis remis depuis plus de 10 jours signalé « sans réponse » ; le projet lié suit le nouveau commercial (D2). salma.rami : affaires APT seulement, ni filtre commercial ni filtre de société (D7). | | |
| COM-C23 | omar.bennani puis nabil.fassi | Affaire « RECETTE C Estimée » sur « RECETTE C Promotion », CA estimé 120 000, **sans aucune pièce liée** : passer En étude, Devis remis, Négociation, puis Accrochée à la main. Ouvrir le Carnet avec nabil.fassi (BBR). | Sans pièce liée, « accrochée » se choisit à la main (règle d'Accroch') ; la fiche affiche « CA estimé, à relier » ; au Carnet, l'affaire compte pour 120 000 HT de commandé, livré nul, marquée « estimé, à relier » (D16). Le recalcul de nuit ne la fait pas reculer (affaire sans lien). | | |
| COM-C24 | chef.projet puis omar.bennani | Après COM-C17. Affaire « RECETTE C Villa Bouznika » accrochée : chef.projet rejette le devis validé (motif « RECETTE C »). omar.bennani ouvre l'affaire, la cloche, le Carnet ; puis « Clore comme ratée » (motif Délai de livraison). | Retour à « négociation », activité citant le devis rejeté (auteur « PROGIX »), avis « alerte » au commercial, dates d'accroche et de clôture effacées, affaire sortie du Carnet ; jamais « ratée » d'office (D4, réserve L7). La clôture ratée, refusée au COM-C17, devient possible. | | |
| COM-C25 | ingenieur, chef.projet, puis omar.bennani | Affaire « RECETTE C Variantes » sur « RECETTE C Promotion », liée à un projet qui porte deux devis (variantes), tous deux envoyés. chef.projet valide le premier. Ouvrir l'affaire et la cloche. | Le second devis est rejeté d'office par la validation du premier : cela ne déclenche ni recul ni avis. L'affaire est « accrochée », sa chronologie ne porte pas de retour à « négociation », le commandé du Carnet est le net HT du seul devis validé (BUSINESS_RULES 15, lot 4). | | |

## Partie D. Crédit client et validations : ouverture de compte, plafonds, cloche

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| COM-D01 | omar.bennani | Créer le prospect « RECETTE D Promotion » (BBR) avec un ICE neuf, sans RC ni IF ; section Crédit client. | Bouton de demande d'ouverture remplacé par un bandeau qui nomme le registre de commerce et l'identifiant fiscal manquants (lot 7, lot 13). | | |
| COM-D02 | omar.bennani | Compléter RC et IF ; Demander l'ouverture de compte BBR avec un commentaire et une pièce jointe (catégorie ouverture de compte). | La fiche est rattachée d'office (partenaire créé, pas de doublon) ; demande à l'étape « validation du manager » ; trace dans la chronologie ; avis aux détenteurs de `com_ouverture_validation` (BUSINESS_RULES 15, Crédit client). | | |
| COM-D03 | omar.bennani | Redemander une ouverture BBR sur la même fiche. | Refus : une demande à la fois par société. | | |
| COM-D04 | hind.alami | Cloche puis Validations > À traiter : refuser la demande sans motif, puis avec le motif « RECETTE D Garanties insuffisantes ». | Motif obligatoire ; demande refusée, le motif devient le commentaire ; omar.bennani (demandeur et titulaire) averti. | | |
| COM-D05 | omar.bennani | Refaire la demande. | Même ligne reprise, retour à la validation du manager, traces des étapes effacées, commentaire remplacé (lot 7). | | |
| COM-D06 | manager.commercial, puis omar.bennani | Valider. Avec omar.bennani, ouvrir Validations. | Étape « revue des ressources » ; avis au responsable administratif ; omar.bennani voit la demande dans « Mes demandes en cours » sans pouvoir agir. | | |
| COM-D07 | responsable.administratif | Valider la revue ; déposer une pièce sur la catégorie ouverture de compte. | Étape « saisie du code client » ; dépôt permis sans droit de modifier la fiche, tant que la demande est en cours (lot 7). | | |
| COM-D08 | khadija.senhaji | Saisir le code client « BBR-C0042 » (déjà pris par la démonstration). | Refus 409 qui nomme l'autre client : code unique par société (D13). | | |
| COM-D09 | khadija.senhaji puis omar.bennani | Saisir « recette-d01 ». Ouvrir la fiche avec omar.bennani. | Code « RECETTE-D01 » (majuscules) dans les conditions BBR avec la date d'ouverture ; fiche passée cliente, qualification « Qualifié » ; trace « Compte client ouvert chez BECOMAR, code RECETTE-D01. » ; demandeur et commercial avertis (D3). | | |
| COM-D10 | nabil.fassi | Même fiche : section Crédit client. Relever les noms et dates des trois intervenants. Puis ouvrir une demande APT (nabil.fassi n'est pas limité). | Noms des intervenants affichés avec leur date ; ouverture APT indépendante de BBR (une ligne par société, D13). | | |
| COM-D11 | omar.bennani | Fiche D01 : demande de plafond BBR à 0, puis à 250 000,555, puis 300 000 avec garantie « Caution bancaire », modalité, motif. | 0 et trois décimales refusés ; demande créée avec le plafond actuel recopié ; avis aux détenteurs de `com_plafond_avis` (lot 7). | | |
| COM-D12 | omar.bennani | Redemander un plafond BBR sur la même fiche. | Refus : une demande à la fois par société. | | |
| COM-D13 | nabil.fassi puis directeur | Avis défavorable avec un texte. Avec directeur : Validations, refuser avec un motif. | La demande part à la décision avec l'avis défavorable ; refus de la direction ; demandeur et auteur de l'avis avertis ; plafond inchangé (lot 7). | | |
| COM-D14 | omar.bennani, nabil.fassi, directeur | Nouvelle demande de 300 000 ; avis favorable ; directeur accorde 250 000 avec une modalité et des conditions. | Plafond BBR de la fiche = 250 000 avec la modalité (Conditions BBR) ; demandeur et auteur de l'avis avertis (D5, D13). | | |
| COM-D15 | omar.bennani puis nabil.fassi | Nouvelle demande ; nabil.fassi choisit « refus direct ». | Demande refusée sans passer par la direction ; demandeur averti. | | |
| COM-D16 | nabil.fassi | Fiche « RECETTE D Promotion » chez APT : demander lui-même un plafond. | Avis favorable d'office (« Demande présentée par le directeur commercial. »), la demande part directement à la décision ; avis aux détenteurs de `com_plafond_decision` (lot 7). Laisser la demande en attente. | | |
| COM-D17 | omar.bennani puis nabil.fassi | Après le COM-D14 (plafond BBR de 250 000) : créer l'affaire « RECETTE D Dépassement » sur ce client avec un CA estimé de 900 000, la faire avancer jusqu'à Négociation. Avec nabil.fassi : fiche du client, Conditions BBR, puis Recouvrement. | Rien n'est bloqué par le plafond ni par l'ouverture de compte : affaire créée et avancée sans message (D3, D5). Le plafond ne se compare qu'à l'encours facturé et livré non facturé : ce client, sans facture, n'a pas de ligne au Recouvrement et aucune alerte ; l'alerte « plafond dépassé » se vérifie au COM-F13. | | |
| COM-D18 | hind.alami | Relever la pastille du menu Validations ; ouvrir la cloche ; ouvrir un avis commercial ; « Tout marquer comme lu ». | Pastille = demandes à traiter selon ses droits ; avis commerciaux et avis d'étapes fusionnés par date ; un avis ouvert est lu ; « Tout marquer comme lu » vide le compteur (lot 13). | | |
| COM-D19 | salma.rami | Validations : relever les demandes listées. Ouvrir par son adresse la fiche « RECETTE D Promotion » puis une demande d'ouverture BBR (identifiants copiés depuis nabil.fassi). Enfin, sur une fiche de son portefeuille (« Marina Développement SA »), tenter par l'API une demande d'ouverture pour BBR, sans rien enregistrer d'autre. | Aucune demande BBR listée ; fiche hors portefeuille et demande BBR introuvables (404) ; demande pour BBR sur une fiche qu'elle voit : refus 403 au message commun des sociétés ; l'écran ne lui propose que APT (lot 7, D13). | | |
| COM-D20 | khadija.senhaji, responsable.administratif | Ouvrir la fiche client du COM-D09 ; chercher Modifier la fiche, puis l'ouverture de compte et les validations. | Consultation de la fiche seulement (pas de modification) ; ils n'interviennent que sur leur étape du circuit (chaque étape se juge par sa fonctionnalité, lot 7). | | |

## Partie E. Réclamations : circuit, délais, escalade, services responsables

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| COM-E01 | secretariat.commercial | Nouvelle réclamation, client « Orangers Bureaux SA », BBR, description « RECETTE E retard de livraison », support Téléphone, origine Décideur, nature de service « retard de livraison », service Logistique, responsable responsable.logistique, délai 24 h. | Numéro RCL-xxxxx-2026 (pas REC), étape « traitement », échéance = enregistrement + 24 h, avis au responsable, note dans la chronologie de la fiche client. | | |
| COM-E02 | secretariat.commercial | Tenter une réclamation sur un prospect (« RECETTE B Béton Atlas » s'il existe, sinon « Négoce Matériaux Doukkala »). | Refus : le client doit être une fiche cliente (lot 8). | | |
| COM-E03 | omar.bennani | Réclamation sur un de ses clients (« Atlas Promotion Immobilière SARL », BBR) ; puis tenter sur « Agdal Hôtellerie SA » chez BBR (tenu par karim.lahlou). | Première acceptée ; seconde refusée : un TC ne saisit que pour ses clients. | | |
| COM-E04 | secretariat.commercial puis responsable.production | Réclamation « RECETTE E poutrelles cassées » sur « Berrechid Logistique SARL », service Production, responsable responsable.production, 48 h. Avec responsable.production : menu, ouvrir la réclamation, traiter avec une action de 3 caractères, puis 20 caractères, type Remplacer, vérification à hier puis à la date par défaut. | Réclamations visible sans aucun droit `com_*` (responsable désigné, D17). Action trop courte et date passée refusées ; date par défaut à 7 jours ; passage en « vérification », avis à la Qualité. | | |
| COM-E05 | responsable.qualite | Vérifier E04 « non efficace » sans commentaire, puis avec commentaire. | Commentaire obligatoire ; retour en traitement, échéance recalculée avec le même délai, relance comptée (1), avis au responsable (D11). | | |
| COM-E06 | responsable.production puis responsable.qualite | Traiter de nouveau ; Qualité : « efficace » ; analyse avec action corrective sans numéro de fiche progrès, puis avec « FP-RECETTE-E06 ». | Numéro de fiche progrès obligatoire avec une action corrective ; réclamation clôturée ; auteur et commercial titulaire avertis ; note de clôture dans la chronologie ; plus aucun dépôt ni action possible (lot 8). | | |
| COM-E07 | manager.commercial puis nabil.fassi | Réclamation E01 en traitement : chercher Réaffecter avec manager.commercial. Avec nabil.fassi : réaffecter au service Logistique, responsable `magasinier`, délai 48 h. | Manager : action absente. Directeur commercial : nouveau responsable, échéance recalculée depuis la réaffectation, escalade remise à zéro, avis au magasinier (lot 8). | | |
| COM-E08 | nabil.fassi | Tenter de réaffecter la réclamation E04 pendant sa vérification. | Refus : réaffectation seulement en traitement. | | |
| COM-E09 | nabil.fassi | Nouvelle réclamation APT sur « Marina Développement SA », service Commercial, responsable omar.bennani (limité à BBR). | Refus : un responsable limité à l'autre société ne verrait pas la réclamation (lot 8). | | |
| COM-E10 | nabil.fassi | Liste avec le filtre « hors délai » ; pastille du menu Réclamations ; cloche. Relire 20 minutes plus tard. | La réclamation de démonstration « palettes d'ancrages » (Agdal Hôtellerie SA, BBR, 24 h) est hors délai (si le préalable est rempli) ; pastille = nombre de réclamations hors délai de son périmètre (les réclamations RECETTE E de 24 h s'y ajoutent le lendemain) ; pour cette réclamation, **un avis d'escalade par personne** : chaque détenteur du droit de réaffectation et le responsable désigné ; aucun second avis au passage suivant de la tâche (15 min) tant que l'échéance ne change pas. | | |
| COM-E11 | nabil.fassi | Paramètres commerciaux > Délais : passer « plus de 48 h » de 120 à 96 heures. Créer une réclamation « RECETTE E délai » avec ce délai. Rétablir **120** aussitôt. | Échéance de la nouvelle réclamation à 4 jours ; les échéances existantes ne bougent pas (D11, lot 16). Valeur 120 rétablie. | | |
| COM-E12 | nabil.fassi | Paramètres > Services : créer « RECETTE E Service » rattaché à la fonction Secrétariat commercial ; tenter de supprimer « Logistique » ; créer une réclamation avec RECETTE E Service et responsable secretariat.commercial ; supprimer le service ensuite. | Service créé (au moins une fonction exigée) ; service utilisé non supprimable (désactivation) ; le responsable se choisit parmi les membres de la fonction (D17). Le service RECETTE, utilisé, se désactive. | | |
| COM-E13 | omar.bennani, responsable.logistique, responsable.qualite | Ouvrir la liste des réclamations avec chacun. | TC : celles de ses clients ou qu'il a enregistrées. Logistique et Qualité : consultation de toutes ; la Qualité vérifie et analyse (lot 8). | | |
| COM-E14 | salma.rami | Ouvrir par son adresse une réclamation BBR (E01). | Introuvable (404). | | |
| COM-E15 | secretariat.commercial | Indicateurs (ouvertes, hors délai, délai moyen, traitements efficaces) ; filtres étape, retard, recherche « RECETTE E ». | Indicateurs cohérents avec la liste ; filtres opérants ; sans filtre, réclamations en cours seulement. | | |
| COM-E16 | responsable.logistique | Réclamation E01 (ou celle du magasinier) : déposer une photo, la supprimer, la redéposer. | Dépôt et suppression par le responsable désigné ; pièce visible sur la fiche (contexte `commercial_reclamation`). | | |
| COM-E17 | omar.bennani | Nouvelle réclamation sur « Atlas Promotion Immobilière SARL » : choisir l'affaire « Résidence Les Jardins d'Anfa, tranche 2 » dans « Affaire concernée ». | Projet et ville repris de l'affaire, société BBR imposée et figée ; trace dans la chronologie de l'affaire (lot 12, lot 8). | | |
| COM-E18 | secretariat.commercial | Réclamation avec deux natures produits, deux natures de service, et la nature « autre » sans précision puis avec. | Précision obligatoire pour « autre » ; supports (mail, fax, verbal, téléphone, écrit) et origines proposés ; natures lues dans les listes réglables. | | |
| COM-E19 | nabil.fassi | Réclamation « RECETTE E visa DC » en traitement (responsable responsable.logistique) : viser lui-même le traitement. | Le directeur commercial (droit de réaffectation) peut viser le traitement ; passage en vérification (lot 8). | | |

## Partie F. CA, objectifs, prévisions, import historique, carnet, recouvrement, tableau de bord, rapport, cohérence avec PROGIX

Préalable des cas F15 à F17 : directeur crée dans Clients et partenaires le client « RECETTE F Négoce SARL » (client final, BBR, ICE neuf).

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| COM-F01 | nabil.fassi | CA commercial > CA réalisé, mois en cours, sans société puis BBR puis APT. | Libellé « CA commercial HT » ; trois décades (1 à 10, 11 à 20, 21 à la fin) dont la somme égale le total ; détail par activité (post-tension, autres activités, « Ventes directes ») additionné (D1). | | |
| COM-F02 | nabil.fassi puis directeur | **Cohérence : CA = factures HT nettes d'avoirs.** Choisir un mois passé avec des pièces (ex. le mois précédent), société BBR. Relever le total et la liste des pièces du CA réalisé. Avec directeur : lister les factures et avoirs de projets puis de ventes directes BBR datés du mois. | Total = somme des factures HT nettes (pour une facture de livraison, HT moins l'acompte déjà facturé) moins les avoirs non annulés **à leur propre date** ; une facture annulée par avoir total compte à sa date, l'avoir à la sienne (D1, lot 2). Refaire pour APT. | | |
| COM-F03 | nabil.fassi | **Cohérence : somme par commercial = total.** Même mois : additionner les lignes par commercial, « Non affecté » compris ; vérifier l'attribution d'une pièce d'un projet lié à une affaire (ex. « Radier Hôtel Agdal » → karim.lahlou). | Somme = total, pour chaque société et sans société ; attribution : commercial de l'affaire, sinon du projet, sinon titulaire à la date de facture, sinon « Non affecté » (D2, lot 9a). | | |
| COM-F04 | directeur puis nabil.fassi | **Cohérence : cessions absentes.** Avec directeur, relever la facture de cession BBR vers « AFRICA PT » (ventes directes, fiche société du groupe) et le projet APT livré depuis le stock BBR. Avec nabil.fassi : CA réalisé du mois de la cession (pièces), Recouvrement (balance, règlements), Carnet, Portefeuille clients. | La cession n'apparaît nulle part : ni au CA, ni dans la balance, ni dans les règlements, ni au carnet, ni au portefeuille (D18, réserve B2). | | |
| COM-F05 | salma.rami | CA commercial et Objectifs. | Seuls son CA attribué et sa ligne d'objectif ; onglets Prévisions, Suivi, Import historique absents ; aucun montant de l'autre société (D7, lot 9a). | | |
| COM-F06 | nabil.fassi | Objectifs, année en cours, BBR : relever objectif, attendu à date, réalisé, réalisation d'omar.bennani ; calculer objectif × part de l'année écoulée. Modifier son objectif à une valeur RECETTE, contrôler, **rétablir 6 000 000**. Tenter un montant négatif et une saisie sans société. | Attendu = objectif × part de l'année écoulée ; réalisation = réalisé ÷ attendu ; négatif et société absente refusés (D7, BUSINESS_RULES 15). Valeur d'origine rétablie. | | |
| COM-F07 | nabil.fassi | Objectifs > détail d'un commercial : conversion, entonnoir, motifs de perte ; comparer avec la liste des affaires de l'année (accrochées, concrétisées, ratées clôturées dans l'année). | Taux de conversion des affaires = (accrochées + concrétisées) ÷ (accrochées + concrétisées + ratées) clôturées dans l'année, libellé distinct du taux des devis ; entonnoir par étape avec taux de passage ; motifs = ratées de l'année (lot 9a). | | |
| COM-F08 | nabil.fassi | Prévisions : **mois suivant** (la démonstration n'y a rien saisi), BBR, saisir une décade d'une région, puis un montant négatif, puis vider la case. Onglet Suivi sur le mois en cours. | Montant enregistré ; négatif refusé ; case vidée : prévision retirée (rien à rétablir). Suivi du mois en cours : réalisé, prévu, écart (réalisé ÷ prévu − 1) par région puis « Sans région » et total, par décade, cumul du mois et cumul de l'année ; une décade pas encore commencée n'est pas comparée (lot 9a). Ne pas toucher aux prévisions du mois en cours ni du mois précédent. | | |
| COM-F09 | nabil.fassi | Import historique : télécharger la trame ; importer, société BBR, année (année en cours − 3), les lignes : « Agdal Hôtellerie SA » 100 000, « Agdal Hôtellerie SA » 50 000, un nom inconnu « RECETTE F Inconnu », « AFRICA PT », un montant négatif. Aperçu, puis confirmer. Réimporter ; puis avec « remplacer ». Retirer la ligne. | Aperçu sans écriture ; deux lignes du même client additionnées (150 000) ; inconnu, société du groupe et négatif en erreur ; réimport « déjà importé », corrigé avec « remplacer » ; ligne retirée (D9, lot 9a). | | |
| COM-F10 | nabil.fassi | CA annuel (cinq ans) pour « Agdal Hôtellerie SA » ; Export Excel. | CA d'une année = CA PROGIX + historique (« dont historique » : années − 2 et − 1 importées par la démonstration) ; évolution = dernière ÷ précédente − 1 ; l'export porte les mêmes chiffres. | | |
| COM-F11 | nabil.fassi | Carnet de commandes : relever commandé, livré, reste par affaire, « Lotissement Al Wifaq, 120 villas », visibilité. | Seules les affaires accrochées non entièrement livrées ; reste = commandé − livré (HT) ; Al Wifaq marquée « estimé, à relier » pour 2 400 000 ; visibilité = reste total ÷ (CA commercial HT des trois derniers mois complets ÷ 3) (D16, lot 10). | | |
| COM-F12 | omar.bennani, responsable.logistique | Carnet > grille : saisir une prévision sur une affaire RECETTE de la partie C si elle existe, sinon lire seulement ; avec logistique, ouvrir toutes les affaires. | TC : ses affaires seulement ; logistique : toutes, modifiables ; non planifié = reste − prévisions du mois en cours et après, jamais négatif (lot 10). Ne pas modifier les prévisions d'affaires de démonstration. | | |
| COM-F13 | nabil.fassi | Recouvrement > Balance âgée du jour, BBR puis APT ; regroupement par client puis par commercial. | Tranches d'Accroch' (moins de 20 j à plus de 180 j), colonne « échu », « dont effets », « dont impayés » ; total = tranches + bons non facturés, « dont impayés » jamais ajouté ; « Atlas Promotion Immobilière SARL » chez APT signalé « plafond dépassé » (plafond de démonstration de 5 000 DH), alerte sans blocage (D14, D15, D5). Somme des sous-totaux par commercial = total général. | | |
| COM-F14 | nabil.fassi puis directeur | **Cohérence : créances = reste des factures.** Choisir « Agdal Hôtellerie SA » chez BBR : relever le total de sa ligne et le détail (relance client). Avec directeur : reste dû de chaque facture de ses projets et de ses ventes directes BBR, bons livrés non facturés. | Total de la ligne = somme des restes positifs des factures (facturé − avoirs − réglé) + bons non facturés en TTC (acompte déduit) ; restes égaux à la liste des factures (lot 2, réserve B4). | | |
| COM-F15 | directeur puis nabil.fassi | **Cohérence : chèque retourné puis régularisé.** Pour « RECETTE F Négoce SARL » : commande de vente, bon de livraison complet, facture, paiement par chèque du total. Puis « Retourné impayé » (date du jour, motif « RECETTE F »). Avec nabil.fassi : Recouvrement > Impayés, Balance (ligne du client), Règlements. | Le retour figure non régularisé ; la ligne de balance porte le reste de la facture et « dont impayés » = montant du chèque, sans l'ajouter au total ; le chèque retourné ne compte plus dans les règlements (lot 3, D15). | | |
| COM-F16 | khadija.senhaji, responsable.administratif, karim.lahlou, omar.bennani, salma.rami | Sur le retour du COM-F15 : khadija.senhaji ajoute un commentaire de suivi, responsable.administratif un second. karim.lahlou ouvre le suivi du retour de démonstration « Radier Hôtel Agdal » (son client chez BBR). omar.bennani cherche ce même retour. salma.rami (APT) ouvre par son adresse le suivi d'un retour BBR. | Commentaires enregistrés (2000 caractères au plus) par la comptabilité client et le responsable administratif ; karim.lahlou lit le suivi sans pouvoir commenter (`com_impayes_suivi`) ; omar.bennani ne voit pas ce retour (hors de son portefeuille) ; salma.rami : introuvable (404, société et portefeuille, réserve B3) ; aucune case « régularisé » à cocher (D15). | | |
| COM-F17 | directeur puis nabil.fassi | Encaisser un virement du total de la facture du COM-F15. Relire Impayés (avec « régularisés »), Balance, Règlements (7 jours). | Retour **régularisé** d'office (nouveau règlement qui solde la facture), « dont impayés » à 0, ligne de balance à 0 (absente ou nulle), virement compté dans le « recouvré 7 jours » (D15, lot 10). | | |
| COM-F18 | nabil.fassi | Impayés (avec régularisés) : retours de démonstration des projets « Résidence Al Massira » (APT) et « Radier Hôtel Agdal » (BBR). Règlements des 7 derniers jours, puis période élargie à 30 jours : repérer un effet reçu en post-tension. | Al Massira régularisé (chèque de 20 000 remplacé par un virement), Radier Hôtel Agdal non régularisé (30 000), avec le commentaire de suivi de la démonstration. Un effet de post-tension non échu est montré à part et ne compte pas dans le recouvré (`compteDansRecouvre` faux). L'effet de démonstration date de 6 jours avant le chargement des données : absent de la fenêtre de 7 jours si la recette se joue plus tard, il se retrouve sur 30 jours (lot 10). | | |
| COM-F19 | nabil.fassi puis omar.bennani | Préalable : une photo existe (voir Environnement). Balance : choisir une photo (« Photo du ... »), puis comparer la balance du jour à cette photo. Avec omar.bennani : balance du jour et photo. | Photo : chiffres figés de la date, sans recouvré ni impayés en cours ; la comparaison affiche le total de la photo à côté du total du jour ; le technico-commercial ne voit que ses clients (pour une photo : ceux qu'il tenait à sa date) (D14). Sans aucune photo proposée : « Bloqué », pas KO. | | |
| COM-F20 | nabil.fassi, omar.bennani, secretariat.commercial | Synthèse commerciale avec chacun. Pour nabil.fassi, sans société puis BBR : comparer aussitôt chaque bloc à son écran (CA réalisé, Objectifs, Carnet, Recouvrement, Affaires, Validations, Réclamations). | Direction : CA du mois et ses décades, réalisé sur attendu à date, taux de conversion de l'équipe, réalisation par commercial, pipeline par étape (nombre et CA estimé), affaires accrochées du mois, sources des affaires accrochées de l'année, actions en retard ou à 7 jours, carnet et visibilité, balance par tranche et créances à plus de 60 jours, « à traiter » (validations, réclamations hors délai), bouton du rapport, « Nouvelle affaire » ; chaque chiffre égal à celui de son écran (aucun calcul parallèle, lot 9b). Technico-commercial : « Bonjour », ses chiffres, « Mon année », prospects devenus clients, « Mes actions ». Secrétariat : pipeline, réclamations et validations, ni CA ni créances. | | |
| COM-F21 | nabil.fassi, omar.bennani | Synthèse > Afficher le rapport, puis Exporter en Excel. Avec omar.bennani, chercher le rapport. | Fichier « Rapport-SNN-AAAA.xlsx » à deux onglets : « Rapport global » (CA commercial HT, affaires, recouvrement, une ligne par commercial suivi plus « Autres et non affecté ») et « Affaires en cours » ; chaque total égal à son écran. Rapport absent et refusé pour le TC (lot 9b). | | |
| COM-F22 | omar.bennani, salma.rami | Recouvrement et Carnet avec chacun ; chercher un client ou une affaire de l'autre société ; sur une ligne de balance, ouvrir la relance d'un client hors portefeuille par son adresse. | Chiffres limités à son portefeuille et à sa société (écart voulu avec BUSINESS_RULES 1, réserve L14) ; relance hors portefeuille introuvable (404). | | |
| COM-F23 | nabil.fassi | **Cohérence : attribution au titulaire.** Après COM-F15. CA réalisé du mois, BBR : repérer la facture de « RECETTE F Négoce SARL » (client sans affaire, sans projet, sans titulaire). Ouvrir la fiche commerciale de ce client, affecter karim.lahlou chez BBR à la date du jour ; relire le CA réalisé. Puis retirer le titulaire et relire. | Avant : facture dans « Non affecté ». Titulaire affecté à une date d'effet au plus tard égale à la date de la facture : la facture passe à karim.lahlou, le total du mois ne change pas et la somme par commercial égale toujours le total. Titulaire retiré : retour à « Non affecté » (D2, lot 9a). Laisser le client sans titulaire. | | |

---

## Couverture des fonctionnalités d'Accroch'

Inventaire repris de la spécification (sections 1.1 à 1.3) et du README d'Accroch'. « Remplacé » : fonction d'Accroch' qui disparaît volontairement parce que PROGIX la donne (spécification 2.3) ; le cas couvre ce qui la remplace.

### Écrans et fonctions

| Fonctionnalité d'Accroch' | Dans PROGIX | Cas |
|---|---|---|
| Connexion, session, déconnexion | Identity de PROGIX (D20) | Cahier général A01 ; COM-A01 |
| Rôles et menu par rôle | Fonctions et droits, menu Commercial | COM-A01, A02, A03, A04 |
| Redirection des services supports vers leur file | Page d'arrivée par fonction | COM-A02 |
| Utilisateurs (création, rôle, région, désactivation) | Remplacé : Paramétrage > Utilisateurs (directeur), région et initiales dans l'Équipe | COM-A12, A17 |
| Mon compte (mot de passe) | Remplacé : Identity de PROGIX | Cahier général A01 |
| Régions commerciales | Paramètres commerciaux (D10) | COM-A16 |
| Tableau de bord direction et TC (KPI, réalisation par commercial, pipeline, accrochées du mois, à traiter, mon année, balance, sources, actions à 7 jours) | Synthèse commerciale | COM-F20 |
| Bouton « Nouvelle affaire » du tableau de bord | Synthèse (`peutCreerAffaire`), Affaires | COM-F20, C01 |
| Prospects : liste par source et statut, recherche, filtres | Prospects | COM-B09, B19 |
| Création d'un prospect, doublon sur la raison sociale | Prospects, doublon normalisé et contrôle des partenaires | COM-B01, B02, B03, B04, B05 |
| Import de prospects (xlsx, csv, titre avant l'en-tête, colonnes reconnues, doublons listés, non affectés comptés, commentaire en note) | Import en aperçu puis confirmation | COM-B06, B07, B08 |
| Export CSV des prospects | Export Excel réservé à la direction commerciale (réserve C12) | COM-B19 |
| Export CSV vers PROGIX, import des clients PROGIX | Remplacé : les clients sont les partenaires | COM-B14, B16 |
| Qualification (nouveau, à qualifier, qualifié, abandonné) | Fiche commerciale | COM-B09 |
| Clients et prescripteurs (onglets, recherche, ajout de prescripteur) | Portefeuille clients, Prescripteurs | COM-B16, B21 |
| Fiche client : identité, contact, conditions, modification | Fiche commerciale, conditions par société (D13) | COM-B11, B13, B14 |
| Chronologie et comptes rendus (client et affaire) | Chronologie de la fiche et de l'affaire | COM-B10, C04, C09 |
| Commercial du client, région recopiée | Portefeuille et historique du titulaire | COM-B12 |
| Masquage des coordonnées, complétion d'une coordonnée manquante | Service Masquage, droit élargi (réserve C2) | COM-A05, A06, A07, A13, B04, B11 |
| Périmètre du TC (ses affaires, ses clients, ses chiffres) | Service Perimetre | COM-A10, B16, B17, C02, F05, F22 |
| Affaires : vue par étape (colonnes) et liste, recherche, filtres | Affaires en colonnes ou en liste | COM-C22, C05 |
| Affaire accrochée à la main, sans commande | Statut manuel sans pièce liée, « estimé, à relier » (D16) | COM-C23 |
| Création et modification d'une affaire (projet, prescripteurs MO, architecte, BET, BCT, décideur) | Affaires (D12) | COM-C01, A07 |
| Étude et offre, technicien d'étude | Étude et offre, ingénieur (D8) | COM-C04 |
| Faire avancer l'affaire (statuts, dates d'étude, d'offre, d'accroche, de clôture) | Statut manuel et statuts automatiques (D4) | COM-C03, C09, C11 |
| Clôture ratée (motif, concurrent à la volée, produit perdu, justificatif) | Clôture ratée | COM-C21 |
| Prochaine action et actions en retard | Prochaine action, suivi de la liste | COM-C05, F20 |
| Passage automatique en concrétisée | Automatique sur bons de livraison ou commande livrée (D16) | COM-C14, C19 |
| Carnet de commandes (commandé, livré, reliquat, six mois, non planifié, visibilité, filtre commercial) | Carnet lu sur les pièces | COM-F11, F12 |
| Saisie du commandé et du livré | Remplacé : devis validés, commandes, bons (lecture) | COM-C11, C14, F11 |
| Livraisons prévues | Livraisons prévues et grille du carnet | COM-C13, F12 |
| Réclamations : enregistrement, numéro, supports, origines, natures | Réclamations RCL | COM-E01, E18 |
| Traitement par le service, délais 24 h, 48 h, plus de 48 h | Services réglables (D17), délais réglables (D11) | COM-E04, E11, E12 |
| Vérification et analyse par la Qualité, retour en traitement, fiche progrès | Circuit en quatre étapes | COM-E05, E06 |
| Réaffectation par le DC | Réaffectation | COM-E07, E08 |
| Escalade hors délai (au chargement des pages) | Tâche de fond toutes les 15 minutes | COM-E10 |
| Indicateurs et filtres des réclamations, badge du menu | Liste et pastille | COM-E10, E15 |
| Périmètre des réclamations | Perimetre.Reclamations | COM-E03, E13, E14 |
| Pièces jointes de réclamation | Contexte `commercial_reclamation` | COM-E16, E06 |
| Objectifs : équipe, attendu à date, réalisé, réalisation, conversion | Objectifs par commercial et par société (D7) | COM-F06, F07 |
| Entonnoir de conversion et motifs de perte | Détail d'un commercial | COM-F07 |
| Saisie des objectifs (DC, DG, admin) | Objectifs | COM-F06 |
| « Mes objectifs » du TC | Objectifs filtrés | COM-F05 |
| Saisie du CA par client et décade, import Excel du CA | Remplacé : CA lu sur factures et avoirs (D1) ; import unique du CA historique (D9) | COM-F01, F02, F09 |
| Prévisions de CA par région et décade | Prévisions | COM-F08 |
| Suivi réalisé, prévu, écart avec cumuls | Suivi | COM-F08 |
| CA par client sur cinq ans, export CSV | CA annuel, export Excel | COM-F10 |
| Balance âgée par client ou commercial, sous-totaux, total, assurance crédit, alerte plafond | Balance du jour (D14), alerte par société (D5) | COM-F13, F22 |
| Import de la balance, saisie d'une situation, date de situation passée | Remplacé : balance du jour et photos hebdomadaires (D14) | COM-F19 |
| Impayés à régulariser, bouton « régulariser » | Remplacé : retours impayés de PROGIX, régularisation constatée et commentaire de suivi (D15) | COM-F15, F16, F17, F18 |
| Saisie d'un règlement, règlements des 7 derniers jours, recouvré 7 jours | Encaissements de PROGIX lus | COM-F15, F17, F18 |
| Saisie d'un impayé | Remplacé : retour impayé en post-tension et en vente directe | COM-F15, F18 |
| Validations : à traiter, mes demandes, notifications, badge | Validations, cloche fusionnée | COM-D06, D18 |
| Ouverture de compte (RC et IF exigés, manager, ressources, comptabilité, code client unique, refus et reprise) | Par société (D3, D13) | COM-D01 à D10, D20 |
| Plafond de crédit (une demande à la fois, avis du DC, décision du DG, avis d'office du DC) | Par société (D5, D13) | COM-D11 à D17 |
| Notifications par événement | Avis du module, cloche | COM-C06, C15, D02, D04, D18, E01, E04, E05, E10 |
| Rapport hebdomadaire Excel (CA, affaires, recouvrement, affaires en cours) | Rapport hebdomadaire | COM-F21 |

### Règles de calcul

| Règle d'Accroch' | Cas |
|---|---|
| Attendu à date, réalisation | COM-F06 |
| Taux de conversion des affaires | COM-F07 |
| Entonnoir (ratée comptée jusqu'à l'étape prouvée) | COM-F07 |
| Une affaire accrochée sans commandé compte pour son CA estimé | COM-C23, F11 |
| Visibilité du carnet en mois de CA | COM-F11 |
| Total de balance comparé au plafond | COM-F13, D17 |
| Échéance de réclamation recalculée au renvoi et à la réaffectation, escalade une fois par échéance | COM-E05, E07, E10 |
| Un TC ne crée pas d'affaire sur le client d'un autre | COM-C02 |

### Ajouts de PROGIX sans équivalent dans Accroch'

Sociétés APT et BBR et comptes limités (COM-A08, A09, C22, D19, E09, E14, F22), rattachement et réunion des fiches (COM-B14, B15), passage client à la première facture (COM-B18), liens aux pièces et reculs (COM-C09 à C20, C24, C25), attribution du CA (COM-F03, F23), demande d'étude et devis signé (COM-C06, C07, C12), cessions exclues (COM-F04), cohérence avec les pièces de PROGIX (COM-F02, F03, F14, F15, F17), paramètres commerciaux (COM-A14 à A19, E11, E12).

### Fonctionnalités d'Accroch' non couvertes

Aucune fonctionnalité d'Accroch' n'est sans cas. Les fonctions retirées volontairement (saisie du CA, import de la balance, saisie des règlements et des impayés, bouton « régulariser », passage manuel en « concrétisée », export CSV vers PROGIX, utilisateurs et « Mon compte » propres, création des comptes par le directeur commercial, escalade au chargement des pages) sont couvertes par le cas de ce qui les remplace.

### Règles non vérifiables à la main sur cette base (ajout CPT Atlas)

Ces points ne peuvent pas être déclarés OK par cette recette ; ils reposent sur les tests automatiques (`Progix.Tests/Commercial`, `Progix.IntegrationTests`) et sont à dire au client tels quels.

| Règle | Pourquoi |
|---|---|
| Ancienne facture d'acompte comptée une seule fois dans le CA (réserve B1) | La base de démonstration n'a pas forcément de facture d'acompte, et il ne s'en crée plus. Si le COM-F02 en rencontre une, la contrôler ; sinon la règle n'est pas jouée. |
| CA d'une facture ancienne gardé par le titulaire de l'époque après un changement de portefeuille (D2) | Une date d'effet ne peut pas être future et aucune facture RECETTE n'est antérieure : COM-F23 ne vérifie que le titulaire du jour. |
| Fonction d'origine réglée à la main qui reçoit le groupe « Activité commerciale » au passage en version 9 | Ne se voit qu'au premier démarrage sur une base d'avant le module. À contrôler sur la production le jour de la mise en service : les fonctions responsable administratif, responsable qualité, responsable logistique et chef de projet ont-elles leurs droits `com_*` ? |
| Commentaire de suivi d'un impayé refusé à un compte limité à l'autre société (réserve B3) | Aucun compte de démonstration n'a à la fois le droit de commenter et une société imposée ; seule la lecture est jouée (COM-F16). |
| Arrêt d'Accroch' : lecture seule un mois puis retrait (D19) | Hors de l'application PROGIX ; relève de la mise en service (lot 19). |
