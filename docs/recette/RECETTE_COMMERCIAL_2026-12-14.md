# Recette du module commercial PROGIX, 2026-12-14

- **Date** : 2026-12-13 et 2026-12-14
- **Environnement** : https://progixx.bacybrains.com (test), comptes de démonstration, données créées préfixées `RECETTE`.
- **Méthode** : six testeurs automatiques (parties A à F), chacun jouant ses cas par écran (Playwright) et par l'API avec la session réelle de chaque compte.
- **Référence** : `docs/recette/CAHIER_RECETTE_COMMERCIAL.md` (128 cas), règles dans `docs/BUSINESS_RULES.md`.
- **Contre-recette** : 2026-12-14, Dev Rubis, après les corrections du commit f285a0c déployées sur l'environnement de test. Les cas rejoués portent un statut dans la colonne « Après correction » ; les autres cas gardent leur statut d'origine.
- **Document de synthèse** : les totaux ci-dessous ont été recomptés ligne à ligne depuis les six fichiers de partie et concordent avec les totaux annoncés par les testeurs.

Types d'écart : **Défaut de l'application** (avec gravité) ou **Attendu du cahier à revoir** (l'application est correcte ou la règle documentée diffère du cahier). Un cas OK peut porter une remarque.

## Synthèse

| Partie | Thème | Testeur | Cas | OK | KO | Bloqué | Non testé | Taux de réussite |
|---|---|---|---|---|---|---|---|---|
| A | Accès, droits, paramétrage | Dev Iris | 20 | 17 | 2 | 1 | 0 | 85,0 % |
| B | Prospects, fiches, portefeuille, prescripteurs | Dev Lynx | 21 | 20 | 1 | 0 | 0 | 95,2 % |
| C | Affaires, pipeline, devis signé, livraisons | Dev Milan | 25 | 22 | 3 | 0 | 0 | 88,0 % |
| D | Crédit client, plafonds, validations, cloche | Dev Nova | 20 | 18 | 2 | 0 | 0 | 90,0 % |
| E | Réclamations | Dev Orion | 19 | 14 | 5 | 0 | 0 | 73,7 % |
| F | CA, objectifs, carnet, recouvrement, rapport | Dev Pulsar | 23 | 22 | 1 | 0 | 0 | 95,7 % |
| **Total** | | | **128** | **113** | **14** | **1** | **0** | **88,3 %** |

### Après correction (contre-recette du 2026-12-14)

| Partie | Thème | Cas | OK | KO | Bloqué | Non testé | Taux de réussite |
|---|---|---|---|---|---|---|---|
| A | Accès, droits, paramétrage | 20 | 19 | 0 | 1 | 0 | 95,0 % |
| B | Prospects, fiches, portefeuille, prescripteurs | 21 | 21 | 0 | 0 | 0 | 100,0 % |
| C | Affaires, pipeline, devis signé, livraisons | 25 | 23 | 2 | 0 | 0 | 92,0 % |
| D | Crédit client, plafonds, validations, cloche | 20 | 20 | 0 | 0 | 0 | 100,0 % |
| E | Réclamations | 19 | 18 | 1 | 0 | 0 | 94,7 % |
| F | CA, objectifs, carnet, recouvrement, rapport | 23 | 23 | 0 | 0 | 0 | 100,0 % |
| **Total après correction** | | **128** | **124** | **3** | **1** | **0** | **96,9 %** |

Avant correction : 113 OK, 14 KO, 1 bloqué sur 128 (88,3 %). Après correction : 124 OK, 3 KO, 1 bloqué sur 128 (96,9 %). Les 11 KO levés sont A06, A20, B17, C13, D10, D20, E03, E04, E15, E17 et F19, rejoués à l'écran. Les 3 KO restants (C09, C18, E18) sont des attendus du cahier à revoir, que le correctif ne touche pas et qui n'ont pas été rejoués ; A16 reste bloqué (non rejoué). Les cas non rejoués gardent leur statut d'origine. Un défaut mineur reste ouvert, hors cas KO : la colonne « Devis signé » encore rognée à 1400 px (AN-08, remarque du cas C12).

Taux de réussite = OK / nombre de cas. Parmi les 17 OK de la partie A, trois sont des variantes (A13, A18, A19) : voir le tableau des cas.

Écarts : 7 défauts de l'application (4 majeurs, 3 mineurs, aucun bloquant) et 6 attendus du cahier à revoir (B17, C09, C18, D18, E15, E18). Les 14 cas KO se répartissent en 9 cas portés par un défaut (A06, A20, C13, D10, D20, E03, E04, E17, F19, regroupés en 7 anomalies) et 5 cas d'attendu du cahier (B17, C09, C18, E15, E18). D18 est OK mais son attendu est à préciser.

## Tous les cas

La colonne « Après correction » donne le statut après les corrections (commit f285a0c) pour les cas rejoués le 2026-12-14. Les cas laissés vides n'ont pas été rejoués : leur statut d'origine reste valable. Les attendus du cahier à revoir (B17, C09, C18, D18, E15, E18) restent notés comme tels.

| Cas | Partie | Intitulé | Statut | Observations courtes | Gravité | Après correction |
|---|---|---|---|---|---|---|
| COM-A01 | A | Arrivée et menu du technico-commercial | OK | Arrivée sur /commercial, « Bonjour Technico-commercial », ses chiffres (CA 9 842,00 DH, portefeuille). | - | OK : Non-régression : omar.bennani arrive sur /commercial, « Bonjour Omar », menu des 10 entrées commerciales attendues. |
| COM-A02 | A | Comptabilité client et secrétariat | OK | Comptabilité : arrivée /commercial/recouvrement, entrées Portefeuille, Recouvrement, Validations, CA commercial. | - |  |
| COM-A03 | A | Entrées de menu des 5 autres fonctions | OK | Manager : tout sauf Paramètres. Resp. administratif : Synthèse, Carnet (bandeau « Lecture seule »), Portefeuille, CA, Recouvrement, Validations. | - |  |
| COM-A04 | A | Pages et onglets refusés à omar.bennani | OK | /commercial/parametres et /tresorerie : « Votre fonction n'a pas accès au module ». | - | OK : Non-régression : /commercial/parametres et /tresorerie refusés (« n'a pas accès au module »). |
| COM-A05 | A | Masquage des coordonnées (Bati Nord Promotion SARL) | OK | omar : « Masqué » (tél., courriel, contact). Manager : 0661 41 22 08 et h.alaoui@batinord.example. | - | OK : Non-régression : omar voit « Masqué » en liste ; manager.commercial lit 0661 41 22 08 et h.alaoui@batinord.example sur la fiche. |
| COM-A06 | A | Coordonnées lisibles pour 5 fonctions | KO | Fiche refusée à l'écran pour la comptabilité client (API 200) : l'écran exige com_tableau. Anomalie AN-01. | Majeure | OK : Comptabilité client ouvre la fiche Agdal Hôtellerie SA à l'écran, coordonnées lisibles (0537 68 20 15, siege@agdal-hotellerie.example). Fonction « RECETTE R Tiers seuls » (com_tiers sans com_tableau) : fiche ouverte, coordonnées « Masqué » faute de com_coordonnees, conforme. |
| COM-A07 | A | Technicien d'étude (yasmine.cherkaoui) | OK | Arrivée /etudes. Liste : 2 affaires (Palmiers APT et une affaire RECETTE C où elle est technicienne). | - |  |
| COM-A08 | A | Salma Rami limitée à Africa PT | OK | Affaires (6), réclamations (2), validations : que de l'APT, pas de filtre de société. | - |  |
| COM-A09 | A | Secrétariat BBR : création de prospect | OK | Pas de champ Société (inutile à ce rôle), société par défaut BBR. | - |  |
| COM-A10 | A | Prospect d'un autre commercial | OK | Recherche « Centrale du Béton Chaouia » chez omar : « Aucun prospect dans cette vue » (API total 0). | - |  |
| COM-A11 | A | Création de la fonction RECETTE A | OK | Fonction « RECETTE A Consultation commerciale » créée à l'écran. | - |  |
| COM-A12 | A | Fonction en consultation + utilisateur recette.a | OK | OK, mais l'ouverture d'une fiche à l'écran bute sur AN-01 (com_prospects sans com_tableau). | - | OK : recette.r2 (com_prospects seul, sans com_tableau) : fiche prospect ouverte à l'écran ; liste en « Lecture seule », pas de bouton Nouveau prospect, coordonnées « Masqué ». |
| COM-A13 | A | Droit com_coordonnees ajouté à chaud | OK | OK en variante : droit pris à chaud, mais com_tableau ajouté pour ouvrir la fiche (AN-01). | - | OK : Droit com_coordonnees ajouté à chaud, sans reconnexion ni com_tableau : fiche rechargée, 0661 41 22 08 et h.alaoui@batinord.example lisibles. |
| COM-A14 | A | Directeur commercial : accès | OK | /parametrage refusé (« n'a pas accès au module Paramétrage »), API /api/fonctions pour omar 403. | - |  |
| COM-A15 | A | Paramètres refusés, listes proposées | OK | manager.commercial et omar : /commercial/parametres refusé. | - |  |
| COM-A16 | A | Régions | Bloqué | Bloqué en partie : création, doublon, suppression d'une région inutilisée et variante région utilisée jouées ; ordre et suppression de Casablanca-Settat refusés (données de démonstration partagées). | Aucune | Bloqué : Toujours bloqué : non rejoué, les deux étapes touchent des données de démonstration partagées. |
| COM-A17 | A | Équipe commerciale | OK | Utilisateur `recette.tc` (technico-commercial, BBR) créé par l'API, ajouté à l'équipe (Fès-Meknès, initiales « rtc » devenues « RTC », hors statistiques) 200. | - |  |
| COM-A18 | A | Listes de choix | OK | OK en variante : valeur RECETTE utilisée refusée à la suppression, désactivation 204 ; suppression de « Salon » non tentée. | - |  |
| COM-A19 | A | Concurrents | OK | OK en variante : concurrent RECETTE porté par une affaire perdue, suppression refusée 409 ; « Prefa Atlas Industries » non touché. | - |  |
| COM-A20 | A | Fonction retirée, affichage téléphone | KO | Pas de défilement horizontal, menu bas OK, mais les listes en cartes n'affichent pas leurs valeurs à 390 px. Anomalie AN-02. | Majeure | OK : technico.commercial à 390 px : Prospects, Affaires (liste), Portefeuille, Carnet, Recouvrement, CA commercial. 0 cellule hors écran sur chaque tableau en cartes, page sans défilement horizontal (largeur 390). Captures cartes-*.png. |
| COM-B01 | B | Création par le secrétariat, sans commercial | OK | POST 200. Fiche statut « Nouveau », aucune condition donc titulaire « à affecter », chronologie « Prospect créé. | - |  |
| COM-B02 | B | Doublon de nom normalisé (« recette b beton-atlas ») | OK | 409 : « Un prospect nommé « RECETTE B Béton Atlas » existe déjà. | - |  |
| COM-B03 | B | Doublon d'ICE 002145698000047 | OK | 409 « Atlas Promotion Immobilière SARL existe déjà dans PROGIX (même ICE) : ouvrez sa fiche au lieu de créer un prospect. | - |  |
| COM-B04 | B | Doublon probable par téléphone 0522 48 15 60 | OK | 409 confirmable=true, partenaire non nommé : « Un client ou partenaire de PROGIX (même téléphone) », id nul, sans bouton d'ouverture (écran vérifié). | - |  |
| COM-B05 | B | Personne physique (CIN RB900001) | OK | « Recettebphysique » : 400 « Personne physique (CIN) : indiquez le prénom puis le nom. | - |  |
| COM-B06 | B | Import : aperçu sans écriture (7 lignes) | OK | Fichier CSV « ; » avec ligne de titre au-dessus et en-tête du format salon, 7 lignes. | - |  |
| COM-B07 | B | Confirmation de l'import | OK | enregistre=true, 5 créés, 2 ignorés listés, nonAffectes=5. | - |  |
| COM-B08 | B | Import par un technico-commercial (« Saisi par » = Omar Bennani) | OK | karim.lahlou : 2 lignes créées, commercial Karim Lahlou dans les deux cas (colonne ignorée), nonAffectes=0. | - |  |
| COM-B09 | B | Qualification et abandon | OK | 204 à chaque changement. Notes « Prospect : Nouveau → À qualifier. | - |  |
| COM-B10 | B | Comptes rendus de chaque type | OK | Les 7 types créés (appel, visite_chantier, rendez_vous, email, devis, relance, note). | - |  |
| COM-B11 | B | Coordonnées masquées sur la fiche B04 | OK | Courriel vide complété (204), il s'affiche ensuite « Masqué » pour omar. | - |  |
| COM-B12 | B | Affectation avec date passée et historique | OK | nabil.fassi : Karim Lahlou à 2026-12-10 puis Omar Bennani à la date du jour (204 deux fois). | - |  |
| COM-B13 | B | Conditions BBR par le technico-commercial | OK | Mode « Virement » et délai « 30 jours » enregistrés (204). | - |  |
| COM-B14 | B | Rattachement : créer le partenaire depuis la fiche | OK | ICE de 15 chiffres, RC, IF. POST rattacher : 200, partenaire créé (existant=false, reunie=false). | - |  |
| COM-B15 | B | Réunion de fiches (après B14) | OK | Avec l'ICE : 409 « RECETTE B Rattachement existe déjà dans PROGIX (même ICE) », confirmable=false, partenaire proposé. | - |  |
| COM-B16 | B | Portefeuille clients, technico-commercial et direction | OK | omar : 6 clients lors du premier relevé (7 au relevé suivant : RECETTE D Promotion apportée par la partie D entre-temps), ses fiches seulement. | - |  |
| COM-B17 | B | Prospect au nom d'un client tenu par un autre | KO | 409 nomme bien le titulaire, mais le lien « Ouvrir la fiche » mène à « fiche inaccessible » (404) au lieu d'un refus 403. Cahier à reformuler. | Mineure | OK : omar.bennani, « Agdal Hôtellerie SA » : 409 qui nomme le titulaire (Karim Lahlou), plus de lien mort, message « Cette fiche n'est pas dans votre portefeuille : demandez au commercial qui la suit, ou à la direction commerciale, de vous l'affecter. ». Pour « Bati Nord Promotion SARL » (fiche d'omar) le lien « Ouvrir la fiche » est conservé. Attendu du cahier toujours à reformuler (le refus 403 nommé n'est pas celui de ce parcours). |
| COM-B18 | B | Fiches clientes Logis Trans Maroc et Atlas Promotion | OK | Logis Trans Maroc : statut client, devenu client le 10/12/2026, alerte « Facturé chez Africa PT / MK4 sans ouverture de compte terminée. | - |  |
| COM-B19 | B | Export Excel de la liste filtrée | OK | manager.commercial : bouton « Excel » présent, export source=Salon 200 (xlsx, 8 lignes RECETTE B, colonnes « Commercial Africa PT / MK4 » et « Commercial BECOMAR »,... | - |  |
| COM-B20 | B | Archivage et restauration | OK | manager.commercial : archive 204, absent de la liste par défaut, présent avec archives=true, restauré 204, traces « Prospect archivé. | - |  |
| COM-B21 | B | Prescripteurs : liste et création | OK | Sans recherche : 9 lignes (architectes, BET, BCT cités ou de ces types), téléphones et courriels « Masqué », mention « visibles que par la direction commerciale et le... | - |  |
| COM-C01 | C | Créer une affaire | OK | AFF-00012-2026, BBR, commercial omar, statut contact. | - |  |
| COM-C02 | C | Portefeuille : client hors portefeuille | OK | karim : recherche "Atlas Promotion" renvoie 0 (API et écran). | - |  |
| COM-C03 | C | Statuts manuels contact, étude, devis remis, négociation | OK | en_etude, devis_remis, négociation acceptés, dates debutEtude/dateOffre posées, chronologie alimentée. | - |  |
| COM-C04 | C | Technicien d'étude | OK | yasmine.cherkaoui ne voit que ses affaires, peut cocher l'étude et écrire le compte rendu ; | - |  |
| COM-C05 | C | Prochaine action en retard | OK | Action datée d'hier : actionEnRetard true, rouge, "Action en retard". | - |  |
| COM-C06 | C | Demande d'étude | OK | 204, statut inchangé, trace en chronologie, avis `a_valider` "Étude demandée : AFF-00012-2026" (lien /projets?nouveau=1&affaire=…) à ingenieur.chef, chef.projet,... | - |  |
| COM-C07 | C | Créer le projet depuis l'affaire | OK | Panneau prérempli (libellé, client grisé, BECOMAR imposé, ville, commercial). | - |  |
| COM-C08 | C | Projet lié visible dans l'affaire | OK | Bloc "Projet lié" : ville, surface 500 m², 2 dalles, état, intervenants (architecte posé par chef.projet ; | - |  |
| COM-C09 | C | Devis envoyé fait passer à "Devis remis" | KO | Devis envoyé sans effet sur une affaire déjà en négociation (le statut ne recule jamais) ; mécanisme OK sur affaire neuve. Cahier à revoir. | Aucune | KO (cahier à revoir) : non rejoué, le correctif n'y touche pas. |
| COM-C10 | C | Visibilité du devis pour le commercial | OK | Brouillon invisible (pieces []). Envoyé : numéro, version, état, HT 400000 / TTC 480000. | - |  |
| COM-C11 | C | Validation du devis : accrochée | OK | chef.projet valide : Accrochée, dateAccroche 2026-12-13, "Négociation → Accrochée (… DEV-00027-2026 v1 validé)" par PROGIX. | - |  |
| COM-C12 | C | Devis signé et cacheté | OK | Avant dépôt : 404 "Aucun devis signé et cacheté par le client n'a été déposé pour ce devis." (écran "Non déposé"). | - | OK : Remarque non corrigée : à 1400 px la colonne « Devis signé » reste hors du cadre de la carte (tableau 620 px dans un conteneur de 523 px, en-tête de 909 à 998 px pour un bord à 901 px, défilement horizontal requis). Le libellé ne passe plus à la ligne, mais la colonne est toujours rognée. Voir AN-08. |
| COM-C13 | C | Livraisons prévues | KO | API OK (négatif refusé 409), mais à l'écran la saisie « -5000 » perd le signe et enregistre +5000 sans message. Anomalie AN-06. | Mineure | OK : Saisie « -5000 » conservée dans le champ (Carnet puis onglet Livraisons prévues de l'affaire) : message « Une prévision de livraison ne peut pas être négative. », rien d'enregistré (champ vide après rechargement). |
| COM-C14 | C | Livraison de toutes les zones : concrétisée | OK | Projet de service (inspection) : visite, rapport PDF déposé, BI-00003-2026 pour la zone 1 (300 m²) : reste accrochée, livré 300000, reste 100000 ; | - |  |
| COM-C15 | C | Nouvelle version du devis : recul | OK | Villa Bouznika AFF-00014-2026, DEV-00028-2026 HT 200000. | - |  |
| COM-C16 | C | Suppression du brouillon v2 | OK | Suppression (204) : v1 redevient valide, affaire Accrochée ("… ; | - |  |
| COM-C17 | C | Statut manuel interdit si pièces liées | OK | Négociation/contact manuels : 409 "Les pièces liées font foi : un devis lié est validé ou une commande de vente est en cours, l'affaire reste accrochée." Perte : 409... | - |  |
| COM-C18 | C | Liens impossibles (déjà lié, autre client, autre société) | KO | Application correcte ; le cahier doit préciser un projet libre d'un autre client et le compte nabil.fassi pour le cas société. | Aucune | KO (cahier à revoir) : non rejoué, le correctif n'y touche pas. |
| COM-C19 | C | Affaire négoce : devis de vente, commande, BL | OK | AFF-00015-2026 sur "RECETTE C Négoce". responsable.ventes.directes (403 sur affaires) crée DEV-00029-2026 (20 × HOU-12 à 8,2 = 164 HT). | - |  |
| COM-C20 | C | Commande sans devis, annulation : recul | OK | AFF-00016-2026 ; CMD-00014-2026 (82 HT) proposée comme candidate et liée : Accrochée. | - |  |
| COM-C21 | C | Clôture ratée avec motif | OK | AFF-00017-2026 : sans motif 400 "Indiquez le motif de la perte." ; | - | OK : Joué en entier à l'écran sur AFF-00021-2026 « RECETTE R Villa Skhirat » (créée à l'écran avec le prospect RECETTE R Promotion). « Confirmer : affaire ratée » désactivé sans motif ; motif Prix, concurrent nouveau « RECETTE R Concurrent » (mention « sera ajouté », visible ensuite dans Paramètres), produit Hourdis, justificatif. Trace « Affaire ratée le 14/12/2026 · motif : Prix · retenue par RECETTE R Concurrent ». Réouverture en Contact : « Affaire rouverte. », perte conservée, trace « Ratée → Contact ». |
| COM-C22 | C | Liste, filtres, totaux, recherche, changement de commercial | OK | nabil : colonnes Contact 2 / 700000, En étude 2 / 2600000, Devis remis 2 / 1250000, Négociation 5 / 4050100, Accrochée 8 / 10200000, Concrétisée 6 / 2562164, Ratée 4... | - |  |
| COM-C23 | C | Affaire estimée sans pièce | OK | AFF-00018-2026 (CA 120000, aucune pièce) passée accrochée à la main. | - |  |
| COM-C24 | C | Devis rejeté : recul puis clôture ratée | OK | chef.projet rejette (annuler, motif "RECETTE C") DEV-00028-2026 validé : négociation, activité "(… v1 rejeté)" par PROGIX, avis alerte, dateAccroche/clôture nulles,... | - |  |
| COM-C25 | C | Variantes de devis | OK | AFF-00019-2026, projet BBR-2026-00020, deux variantes envoyées DEV-00030-2026 (HT 150000) et DEV-00031-2026 (HT 250000, via dupliquer). | - |  |
| COM-D01 | D | Prospect sans RC ni IF : bandeau | OK | Prospect créé (API POST /api/commercial/prospects, ICE neuf, BBR). | - |  |
| COM-D02 | D | Demande d'ouverture BBR avec commentaire et pièce | OK | RC et IF saisis (PUT fiche, 204). Pièce déposée par l'écran, demande envoyée par l'écran avec le commentaire. | - |  |
| COM-D03 | D | Redemande avec une demande en cours | OK | 409 « Une demande d'ouverture de compte est déjà en cours chez BECOMAR. | - |  |
| COM-D04 | D | Refus sans motif puis avec motif | OK | Écran de hind.alami : cloche (avis présent), Validations, « Traiter l'étape », « Refuser » : « Confirmer le refus » désactivé tant que le motif est vide, actif avec «... | - |  |
| COM-D05 | D | Redemande après refus | OK | Même ligne reprise (même identifiant a1034ff0...), étape de nouveau « Validation du manager commercial », validation et revue vidées, commentaire remplacé par «... | - |  |
| COM-D06 | D | Validation du manager, vue du demandeur | OK | manager.commercial : étape « Revue des ressources » (revue_ressources). | - |  |
| COM-D07 | D | Revue administrative et dépôt de pièce | OK | Étape « saisie_comptabilite » après validation. responsable.administratif : écran fiche sans aucun bouton (Modifier, Demander, Traiter), dépôt de RECETTE_D_revue.txt... | - |  |
| COM-D08 | D | Code client déjà pris | OK | khadija.senhaji, code BBR-C0042 : 409 « Le code BBR-C0042 est déjà attribué à Nouvelle Vague Construction SARL chez BECOMAR. | - |  |
| COM-D09 | D | Saisie du code et fiche cliente | OK | Code saisi « recette-d01 », enregistré « RECETTE-D01 ». | - |  |
| COM-D10 | D | Intervenants et ouverture APT indépendante | KO | Après ouverture, la carte BECOMAR n'affiche plus les noms et dates des trois intervenants (présents dans l'API). Anomalie AN-05. | Mineure | OK : Fiche RECETTE D Promotion vue par nabil.fassi : carte BECOMAR « Compte ouvert le 13/12/2026 » avec Manager commercial, Direction des ressources (Responsable administratif) et Comptabilité client (Khadija Senhaji), chacun « Fait le 13/12/2026 par ... ». |
| COM-D11 | D | Demande de plafond : validations | OK | omar.bennani, BBR : montant 0 refusé (400 « Indiquez un montant positif. | - |  |
| COM-D12 | D | Redemande de plafond | OK | 409 « Une demande de plafond est déjà en cours chez BECOMAR. | - |  |
| COM-D13 | D | Avis défavorable puis refus direction | OK | OK ; le refus d'un plafond est accepté sans motif (non obligatoire, contrairement à l'ouverture de compte). Voir remarques. | - |  |
| COM-D14 | D | Plafond accordé 250 000 | OK | Nouvelle demande de 300 000 DH, avis favorable (nabil.fassi), décision par l'écran du directeur (Validations, « Décider ») : accordé 250 000 DH, modalité « RECETTE D... | - |  |
| COM-D15 | D | Refus direct du directeur commercial | OK | Nouvelle demande de 400 000 DH (plafond actuel recopié : 250 000). | - |  |
| COM-D16 | D | Demande du directeur commercial chez APT | OK | nabil.fassi, APT, 150 000 DH : statut attente_direction d'emblée, avis « Demande présentée par le directeur commercial. | - |  |
| COM-D17 | D | Affaire sans blocage par le plafond | OK | omar.bennani : AFF-00013-2026 « RECETTE D Dépassement », CA estimé 900 000 DH, BBR, passée en_etude, devis_remis puis négociation sans aucun message (204). | - |  |
| COM-D18 | D | Pastille, cloche, avis lu, tout lu (hind.alami) | OK | OK ; l'ordre du cahier (ouvrir un avis puis « Tout marquer comme lu ») n'est pas praticable tel quel : cloche fermée et compteur à 0. Cahier à préciser. | Aucune | OK : Cas non rejoué : l'attendu du cahier reste à préciser. |
| COM-D19 | D | salma.rami : périmètre APT | OK | Validations : aucune demande BBR, « RECETTE D » non listé ; | - |  |
| COM-D20 | D | khadija.senhaji et responsable.administratif : consultation seule | KO | Comptabilité client : refus 403 corrects à l'API, mais fiche client inaccessible à l'écran (même cause que A06). Anomalie AN-01. | Majeure | OK : khadija.senhaji (comptabilité client) : fiche Agdal Hôtellerie SA ouverte à l'écran, coordonnées lisibles. Refus d'écriture 403 non rejoués. |
| COM-E01 | E | Nouvelle réclamation, circuit de départ | OK | Saisie par l'écran (secretariat.commercial). Numéro RCL-00005-2026 (format RCL, pas REC), étape « Traitement », société BBR. | - |  |
| COM-E02 | E | Réclamation sur un prospect refusée | OK | « RECETTE B Béton Atlas » (prospect) puis « Négoce Matériaux Doukkala » (prospect) : POST répond 409 « Une réclamation se rattache à un client, pas à un prospect. | - |  |
| COM-E03 | E | Technico-commercial : ses clients seulement | KO | API correcte (portefeuille respecté), mais le sélecteur de client est vide à l'écran pour un technico-commercial. Anomalie AN-03. | Majeure | OK : omar.bennani, « Nouvelle réclamation » : le sélecteur propose 7 clients de son portefeuille (Atlas Promotion Immobilière SARL, Berrechid Logistique SARL, Fondation Atlas Santé, Hôtel Palmeraie Ouarzazate SA, Nouvelle Vague Construction SARL, RECETTE D Promotion, Syndic Résidence Al Andalous), pas Agdal Hôtellerie SA (tenu par karim). RCL-00018-2026 « RECETTE R » créée à l'écran. |
| COM-E04 | E | Responsable désigné sans droit com_* : traiter | KO | Le responsable désigné sans droit com_* n'ouvre pas sa réclamation à l'écran (API OK). Anomalie AN-04. | Majeure | OK : responsable.production (aucun droit com_*) : la liste des réclamations s'ouvre (RCL-00018 et RCL-00019 visibles) et la fiche RCL-00018-2026 aussi, avec le formulaire « Viser le traitement » (type, action menée, vérification prévue). Aucun menu Commercial, normal. |
| COM-E05 | E | Vérification non efficace | OK | Écran responsable.qualite : le bouton « Renvoyer en traitement » est grisé sans commentaire ; | - |  |
| COM-E06 | E | Efficace, analyse, clôture | OK | Traitement repris (API, voir A2), vérification « Efficace » : passage en Analyse. | - |  |
| COM-E07 | E | Réaffectation par le directeur commercial | OK | manager.commercial sur RCL-00005 : aucun bouton Réaffecter, aucun formulaire de visa. | - |  |
| COM-E08 | E | Réaffectation refusée en vérification | OK | Au moment de ce cas, RCL-00007 (E04) était déjà clôturée (E06 vient avant dans le cahier) : j'ai créé RCL-00008-2026 (responsable.logistique, traitement visé : étape... | - |  |
| COM-E09 | E | Responsable limité à l'autre société | OK | nabil.fassi, APT, Marina Développement SA, service Commercial, omar.bennani : 409 « Ce responsable est limité à BECOMAR : il ne verrait pas cette réclamation. | - |  |
| COM-E10 | E | Hors délai, pastille, cloche, escalade | OK | Lecture 2026-12-13T23:53Z puis 2026-12-14T00:14Z (21 min après). | - |  |
| COM-E11 | E | Délais modifiés puis rétablis | OK | Par l'écran (Paramètres commerciaux, onglet Délais) : « plus de 48 h » 120 passé à 96, « Délais enregistrés. | - |  |
| COM-E12 | E | Services des réclamations | OK | Création du service « RECETTE E Service » (fonction Secrétariat commercial) par l'écran ; | - |  |
| COM-E13 | E | Périmètres de lecture | OK | Base de 13 réclamations (11 ouvertes + 2 clôturées) vue par nabil.fassi. | - |  |
| COM-E14 | E | Réclamation de l'autre société | OK | salma.rami (APT seulement) sur l'adresse de RCL-00005 (BBR) : écran « Cette réclamation n'existe pas ou n'est pas accessible. | - |  |
| COM-E15 | E | Indicateurs, filtres, recherche | KO | Indicateurs et filtres cohérents, mais la recherche « RECETTE E » renvoie 0 ligne (la recherche ne couvre pas la description). Cahier à revoir en partie. | Mineure | OK : manager.commercial : « RECETTE E » renvoie 14 lignes (recherche sur la description), « contre-recette E03 » 1 ligne (RCL-00018), « Orangers » 8, « RCL-00005 » 1. Le champ annonce « Numéro, client, projet ou description ». Cahier : à reformuler quand même (il citait seulement numéro, client, projet). |
| COM-E16 | E | Pièces jointes de réclamation | OK | Écran, responsable.logistique sur RCL-00009 dont il est le responsable : dépôt d'une photo PNG (Pièces jointes 0 puis 1), suppression (retour à 0), nouveau dépôt (1). | - |  |
| COM-E17 | E | Réclamation liée à une affaire | KO | API correcte (projet, ville, société repris de l'affaire), mais écran impossible pour un technico-commercial (même cause que E03). Anomalie AN-03. | Majeure | OK : omar.bennani à l'écran : client Atlas Promotion Immobilière SARL, liste « Affaire concernée » avec AFF-00001-2026, projet « Résidence Les Jardins d'Anfa, tranche 2 » et ville Casablanca repris, société BBR : RCL-00019-2026 créée. |
| COM-E18 | E | Natures, supports, origines | KO | « Autre » sans précision est accepté (nature de service ou de produit) ; la règle documentée ne l'exige que pour le type de traitement. Cahier à revoir. | Mineure | Accepté en l'état : précision facultative pour l'instant, décision de Yassine du 2026-12-14. |
| COM-E19 | E | Visa du directeur commercial | OK | RCL-00017-2026 en traitement (responsable.logistique). | - |  |
| COM-F01 | F | CA réalisé, décades, activités | OK | Libellé « CA commercial HT » (écran). Décembre 2026 : total 2 392 236,50 (sans société), BBR 904 165, APT 1 488 071,50 ; | - |  |
| COM-F02 | F | Cohérence CA = factures HT nettes d'avoirs | OK | Novembre BBR : 395 573 = FAC-00004 (376 160) + négoce FAC-00016 (1 230) + FAC-00006 (18 183) + FAC-00005 annulée par avoir (193 640 à sa date, 21/11) moins AV-00002... | - |  |
| COM-F03 | F | Cohérence somme par commercial = total, attribution | OK | Somme des lignes par commercial, « Non affecté » compris, égale au total pour décembre, novembre, octobre, septembre, août, avec et sans société. | - |  |
| COM-F04 | F | Cessions absentes | OK | Cessions BBR vers AFRICA PT relevées par directeur : FAC-00007-2026 (1 900 HT, 05/12) et FAC-00014-2026 (600 HT, 13/12), plus des BL vers AFRICA PT. | - |  |
| COM-F05 | F | Vue du technico-commercial limité à une société (salma.rami) | OK | CA : seulement ses 926 480 (APT), une seule ligne commercial, un seul domaine (post-tension) ; | - |  |
| COM-F06 | F | Objectifs, modification et rétablissement | OK | Omar Bennani, BBR, 2026 : objectif 6 000 000, attendu 5 703 870,92 (prorata exact au jour et à l'heure, 0,95064), réalisé 1 529 096, réalisation 26,8 % (1 529 096 /... | - |  |
| COM-F07 | F | Détail commercial : conversion, entonnoir, motifs | OK | Pour les 7 commerciaux BBR et APT, recalcul à partir des fiches d'affaires : gagnées, ratées, clôturées, taux, en cours, entonnoir (créées en 2026 ayant atteint... | - |  |
| COM-F08 | F | Prévisions et Suivi | OK | Mois suivant (01/2027), BBR, aucune prévision au départ. | - |  |
| COM-F09 | F | Import historique | OK | Fichier de 5 lignes pour BBR, 2023 (en-tête « CA 2023 ») : Agdal Hôtellerie SA 100 000 et 50 000, « RECETTE F Inconnu » 70 000, AFRICA PT 40 000, Atlas Santé -1 000. | - |  |
| COM-F10 | F | CA annuel cinq ans, export Excel | OK | Agdal Hôtellerie SA (BBR) : 2024 = 1 500 000 (dont historique 1 500 000), 2025 = 2 200 000 (dont historique 2 200 000), 2026 = 260 036 (PROGIX seul, historique 0,... | - |  |
| COM-F11 | F | Carnet de commandes | OK | 7 affaires accrochées non entièrement livrées (les 4 concrétisées en sont absentes) ; | - |  |
| COM-F12 | F | Grille du carnet : TC et logistique | OK | Aucune affaire RECETTE de la partie C n'est accrochée (RECETTE C Tour Anfa est en négociation) : lecture seule, aucune prévision modifiée. | - |  |
| COM-F13 | F | Balance âgée du jour | OK | Sept tranches (Moins de 20 j à Plus de 180 j), colonnes échu, dont effets, dont impayés, bons non facturés. | - |  |
| COM-F14 | F | Cohérence créances = reste des factures | OK | Agdal Hôtellerie SA (BBR) : ligne 311 728,32 = reste FAC-00011 (projets, 311 256 TTC, impayée) + reste FAC-00018 (négoce, 472,32 sur 787,20 TTC) ; | - |  |
| COM-F15 | F | Chèque retourné puis régularisé (retour) | OK | Client « RECETTE F Négoce SARL » créé (ICE 009876543210183, client final). | - |  |
| COM-F16 | F | Suivi des impayés et droits | OK | khadija.senhaji et responsable.administratif : commentaires enregistrés (200) sur le retour du F15 ; | - |  |
| COM-F17 | F | Virement qui solde : régularisation d'office | OK | Virement « RECETTE F VIR 1 » de 1 200 sur FAC-00019 : facture payée (reste 0) ; | - |  |
| COM-F18 | F | Impayés de démonstration, effets | OK | Résidence Al Massira (APT, client Souss Habitat) : chèque CHQ 9100 01 de 20 000, régularisé. | - |  |
| COM-F19 | F | Photo de la balance | KO | Photo du jour non figée : choisir la date du jour affiche la balance du jour (photo: false, total 4 062 582,24 au lieu de 3 582 582,24). Anomalie AN-07. | Mineure | OK avec réserve. directeur : « Photo du 13/12/2026 » affiche 3 582 582,24 DH, sans colonne « Recouvré 7 j » ; omar.bennani 800 086,56 DH, comme avant. Le serveur est maintenant au 14/12 : le cas « photo dont la date est celle du jour » n'est plus rejouable avant la photo du lundi à 5 h (API : ?situation=2026-12-14 sans photo renvoie la balance du jour, normal). |
| COM-F20 | F | Synthèse commerciale (trois profils) | OK | nabil.fassi (sans société puis BBR) : CA du mois et décades, réalisé sur attendu, taux de conversion de l'équipe, réalisation par commercial, pipeline par étape... | - |  |
| COM-F21 | F | Rapport hebdomadaire et export Excel | OK | Écran : « Rapport S50-2026, arrêté au 13/12/2026 ». | - |  |
| COM-F22 | F | Portefeuille et société des TC | OK | omar.bennani : balance BBR, 3 clients à lui (800 086,56), carnet 1 affaire. | - |  |
| COM-F23 | F | Attribution au titulaire | OK | FAC-00019-2026 (1 000 HT) du client RECETTE F Négoce SARL : « Non affecté » (origine non_affecte) avant. | - |  |

## Anomalies, par gravité

Aucune anomalie bloquante, ni avant ni après correction. Classées : majeures, puis mineures, puis sans gravité (attendu du cahier).

| Réf. | Gravité | Classement | Cas | Titre | Observé | Attendu | Piste | Après correction |
|---|---|---|---|---|---|---|---|---|
| AN-01 | Majeure | Défaut de l'application | A06, D20 (aussi A12, A13, remarque A4) | Fiche client ou prospect refusée à l'écran sans le droit com_tableau | Avec com_tiers (comptabilité client) ou com_prospects seuls, l'écran /commercial/fiches/[id] affiche « Votre fonction n'a pas accès au module « Synthèse commerciale » ». L'API répond 200 pour les mêmes comptes. Le lien vers la fiche depuis Validations mène à une impasse. | Fiche lisible avec les droits com_tiers ou com_prospects. | web/src/lib/nav.ts : itemPour rattache /commercial/fiches/[id] à l'entrée « Synthèse commerciale » (préfixe le plus long), donc accesPage exige com_tableau. Ajouter une entrée ou un OU pour les fiches (com_tiers, com_prospects). | OK. A06, A12, A13, D20 rejoués à l'écran, fiche ouverte sans com_tableau (comptabilite.client, khadija.senhaji, fonctions RECETTE R com_tiers seul et com_prospects seul). |
| AN-02 | Majeure | Défaut de l'application | A20 | Téléphone 390 px : les listes en cartes n'affichent pas leurs valeurs | Prospects, Affaires (liste), Portefeuille, Carnet, Recouvrement, CA commercial : seuls titres et intitulés visibles, les valeurs sont hors écran (tableaux de 720 à 1300 px dans 390 px). | Cartes « intitulé : valeur » lisibles. | Classe min-w-[...px] sur chaque tableau-cartes : la règle mobile de globals.css ne la neutralise pas. Ajouter min-width: 0 !important dans le @media (max-width: 767px). | OK. 6 écrans à 390 px, valeurs des cartes visibles, 0 cellule hors écran. |
| AN-03 | Majeure | Défaut de l'application | E03, E17 | Technico-commercial : sélecteur de client vide pour une nouvelle réclamation | GET /api/clients/recherche renvoie 403 (« Votre fonction ne permet pas de rechercher des clients ») pour omar.bennani, karim.lahlou, rim.sqalli. Le bouton « Nouvelle réclamation » est proposé mais on ne peut choisir ni client ni affaire. L'API de saisie fonctionne. | Le client du portefeuille est proposé et choisissable. | commercial/reclamations/nouvelle.tsx : PartenaireCombo sans l'option commercial. Utiliser l'option qui appelle /commercial/partenaires (déjà employée dans fiches/[id]/identite.tsx), en limitant la liste aux clients. | OK. Sélecteur de clients du portefeuille d'omar.bennani, RCL-00018 (E03) et RCL-00019 avec affaire (E17) créées à l'écran. |
| AN-04 | Majeure | Défaut de l'application | E04 | Responsable désigné sans droit com_* : écran de sa réclamation fermé | responsable.production (et le magasinier après réaffectation) : aucun menu Commercial, la cloche et l'adresse directe mènent à « Votre fonction n'a pas accès au module « Réclamations » ». L'API autorise détail et traitement (peutTraiter=true). Reproduit 2 fois. | Le responsable désigné ouvre et traite sa réclamation sans autre droit (décision D17, BUSINESS_RULES). | layout.tsx (garde niveau 0) via accesPage dans nav.ts : ajouter une exception pour /commercial/reclamations/[id] (la liste restant filtrée par l'API). | OK. responsable.production ouvre liste et fiche, formulaire de traitement présent. |
| AN-05 | Mineure | Défaut de l'application | D10 | Intervenants de l'ouverture non affichés une fois le compte ouvert | La carte de la société se limite à « Compte ouvert le ... » : noms et dates du manager, de la direction des ressources et de la comptabilité ne sont plus visibles (ils existent dans l'API). Pendant l'instruction ils s'affichent. | Relever noms et dates des trois intervenants sur la fiche. | commercial/fiches/[id]/credit.tsx vers la ligne 132 : EtapesOuverture n'est rendu que dans la branche « pas encore ouvert ». | OK. Noms et dates des trois intervenants affichés sur la carte du compte ouvert. |
| AN-06 | Mineure | Défaut de l'application | C13 | Livraisons prévues : le signe moins est supprimé à la saisie | Saisir -5000 enregistre +5000 (PUT 204) sans message, reproduit 2 fois. L'API refuse bien le négatif (409). | Refus avec « Une prévision de livraison ne peut pas être négative » ou saisie négative impossible avec message. | filtrerDecimal (web/src/lib/utils.ts) retire le signe avant l'envoi : refuser explicitement le signe à l'écran avec un message, ou le laisser passer jusqu'à l'API. | OK. Signe conservé, message de l'API affiché, rien d'enregistré (Carnet et fiche d'affaire). |
| AN-07 | Mineure | Défaut de l'application | F19 | Photo de la balance du jour non consultable figée | Choisir « Photo du 13/12/2026 » (date du jour) renvoie la balance du jour (photo: false, colonne Recouvré 7 j, total 4 062 582,24 au lieu de 3 582 582,24). Reproduit avec deux comptes. La comparaison à la photo donne les bons totaux. | Chiffres figés de la date de la photo, sans recouvré ni impayés en cours. | RecouvrementEndpoints.cs : var photo = situation is { } d && d != aujourdhui. Ne proposer que les dates antérieures, ou lire la photo quand elle existe pour la date du jour. | OK avec réserve. Photo passée figée (3 582 582,24 DH). Photo de la date du jour non rejouable pour l'instant. |
| AN-08 | Mineure | Défaut de l'application (remarque C12 non corrigée) | C12 | Colonne « Devis signé » des pièces liées rognée à 1400 px | Fiche d'affaire, Pièces liées, à 1400 px : tableau de 620 px dans un conteneur de 523 px, la colonne « Devis signé » (lien Télécharger) est hors du cadre de la carte, visible seulement en faisant défiler le tableau. | Colonne lisible sans défilement. | affaires/pieces.tsx : table min-w-[620px] dans une carte étroite (colonne de gauche). Le correctif whitespace-nowrap n'agit pas sur la largeur : réduire min-w ou la largeur des colonnes, ou passer l'affichage en cartes plus tôt. | KO. Colonne « Devis signé » encore hors du cadre à 1400 px : correctif insuffisant. |
| CR-01 | Mineure | Attendu du cahier à revoir | B17 | Prospect au nom d'un client tenu par un autre : lien d'ouverture mort | Le 409 nomme bien le titulaire. Le lien « Ouvrir la fiche » mène à /commercial/fiches/{id} : 404 « fiche inaccessible », pas le 403 du cahier, qui n'est atteignable que par POST /fiches/partenaire/{id}. Le cahier suppose le parcours « partenaire proposé » alors que la fiche commerciale existe déjà. | Cahier : reformuler (message 409 nommant le titulaire). Application : option d'améliorer le lien. | ProspectsEndpoints.cs (branche doublon parmi les fiches) et PanneauDoublons dans prospect-sheet.tsx : n'envoyer l'id que si la fiche est dans le périmètre de l'appelant, ou joindre le partenaire. | Application corrigée (message au lieu du lien mort, OK). Cahier toujours à reformuler. |
| CR-05 | Mineure | Attendu du cahier à revoir (en partie) | E15 | Recherche « RECETTE E » sans résultat | Indicateurs et filtres cohérents. La recherche porte sur numéro, client et projet (placeholder cohérent), pas sur la description où se trouve le marqueur RECETTE E ; « Orangers » et « RCL-00005 » fonctionnent. | Cahier : chercher par client ou numéro. Option côté application : étendre la recherche à la description. | ReclamationsEndpoints.cs : recherche numéro, client, projet. | Application corrigée (recherche sur la description, OK). Cahier à mettre à jour. |
| CR-06 | Mineure | Attendu du cahier à revoir | E18 | Nature « Autre » acceptée sans précision | RCL-00014 (service) et RCL-00015 (produit) enregistrées sans précision. La précision n'est exigée que pour le type de traitement « Autre » (409 « Précisez le traitement. »), conformément à docs/commercial/regles-lot-8.md. | Cahier : retirer l'exigence de précision pour la nature, ou décider d'une nouvelle règle métier. | CircuitReclamation.ErreurNature exige une nature ou un texte libre. | Décision de Yassine (2026-12-14) : précision facultative pour l'instant, point à reprendre plus tard. |
| CR-02 | Aucune | Attendu du cahier à revoir | C09 | Devis envoyé : « Devis remis » impossible depuis une affaire en négociation | Pipeline.Decider ne fait jamais reculer un statut ; l'enchaînement C03 (négociation) puis C09 est incompatible avec l'attendu. Mécanisme vérifié sur une affaire neuve (contact vers devis remis, activité PROGIX, dateOffre posée). | Cahier : partir d'une affaire en contact ou en étude. | Aucune correction de code. | Inchangé, non rejoué : cahier à corriger. |
| CR-03 | Aucune | Attendu du cahier à revoir | C18 | Liens impossibles : trois messages dépendent des données et du compte | Application correcte. Le projet démo « Clinique Atlas Santé » est déjà lié (message « déjà liée »), le projet APT est introuvable pour un commercial BBR seul ; le message « autre société » n'apparaît qu'avec nabil.fassi. | Cahier : préciser un projet libre d'un autre client et le compte nabil.fassi pour le cas société. | Aucune correction de code. | Inchangé, non rejoué : cahier à préciser. |
| CR-04 | Aucune | Attendu du cahier à revoir | D18 | Cloche : l'ordre « ouvrir un avis puis Tout marquer comme lu » n'est pas praticable | Cas OK sur le résultat final. Dès qu'on clique un avis, la cloche se ferme et le compteur local tombe à 0 alors que 7 avis restent non lus côté serveur ; le lien « Tout marquer comme lu » n'est plus proposé. Découle du code (fermeture de la cloche = vu en local). | Cahier : jouer « Tout marquer comme lu » avant d'ouvrir un avis, ou dans une nouvelle session. | Aucune correction de code requise (à décider si le comportement doit changer). | Inchangé, non rejoué : cahier à préciser. |

Notes de classement : D20 a été noté mineur par le testeur (la saisie du code client reste possible depuis Validations) mais il a la même cause que A06 : il est rattaché à AN-01, majeure. B17 et E15 sont classés « attendu du cahier à revoir » avec une amélioration possible côté application. D18 est OK, son écart est listé parce que le cahier est à préciser.

## Cas bloqués

| Cas | Statut | Raison | Reste à jouer | Après correction |
|---|---|---|---|---|
| COM-A16 | Bloqué (partiel) | Deux étapes modifiaient des données de démonstration partagées et ont été refusées par la sécurité d'exécution : le changement d'ordre des régions et la suppression de « Casablanca-Settat ». Joués : création d'une région RECETTE, doublon refusé 409, suppression d'une région inutilisée 204, variante « région utilisée » (suppression refusée 409, désactivation 204). | Ordre des régions et suppression de « Casablanca-Settat » (refus attendu 409), à jouer par le responsable de la recette sur une donnée qu'il accepte de modifier. | Toujours bloqué : non rejoué, donnée de démonstration partagée. |

## Remarques hors cas

**Partie A**

- Affaires, téléphone : le menu « Toutes les sources » dépasse du bord droit de l'écran (rogné).
- chef.projet (com_affaires en consultation) : pas de bandeau « Lecture seule » sur Affaires, sans doute l'effet de OU.cAffaires = ["etude"]. Les actions sont bien refusées par l'API. À confirmer.
- responsable.administratif sur une fiche client : GET /api/commercial/prospects/options répond 403, sans effet visible.
- Dans le menu, « Synthèse commerciale » reste surlignée sur Prospects (même cause que AN-01, préfixe /commercial).
- Des comptes de démonstration portent encore le libellé « Agent commercial (démo) » avec la fonction Technico-commercial.
- Cahier A16, A18, A19 : suppression de valeurs de démonstration utilisées (Casablanca-Settat, Salon, Prefa Atlas) remplacée par des valeurs RECETTE, même règle codée. A07 : décideur vide, masquage constatable seulement par l'indicateur API.

**Partie B**

- Cahier B06 : le statut des lignes ignorées est « doublon », pas « déjà présent » mot pour mot. Cahier B07 : la note est « Importé depuis fichier.csv (...) », avec l'extension.
- B02 : le titulaire n'est pas cité car la fiche créée par le secrétariat n'en avait pas ; le message ajoute « suivi par X » quand il existe.
- Import : le mot « Poutrelles » donne aussi « Poutres PP » (motif poutre de MotsProduits dans ImportProspects.cs). Défaut mineur de reconnaissance, hors cahier.
- B16 : l'ouverture de « Bâtisseurs de l'Atlas » a créé une fiche sur un client de démonstration, comme le cas le demande.

**Partie C**

- Les codes AFF sont numérotés par société et par année : AFF-00012-2026 existe en BBR et en APT, la recherche par numéro renvoie les deux et les titres d'avis sont ambigus.
- Les données de démonstration ne sont pas antidatées : le signal « sans réponse depuis plus de 10 jours » n'est pas observable sans donnée dédiée.
- C12 : colonne « Devis signé / Télécharger » tronquée à 1400 px dans Pièces liées. C14 : prévisions supérieures au reste à livrer sans alerte au Carnet ; libellés bruts « pièce livraison » et « pièce supprimé » dans les activités automatiques.
- Effet de bord de test : un PUT étude avec dateOffre nulle (C04) a effacé la date d'offre posée en C03 sur AFF-00012-2026.

**Partie D**

- D13 : un refus de plafond est accepté sans motif (ni écran ni API), contrairement à l'ouverture de compte. À décider si un motif doit être obligatoire.
- D08 : message « code déjà attribué » observé par l'API seulement (code BBR-C0042 accepté chez APT, unicité par société).

**Partie E**

- E05 : la Qualité voit le bandeau « Lecture seule » alors qu'elle peut vérifier et analyser. E02 : le sélecteur propose un prospect rattaché, refusé seulement à l'enregistrement.
- Cahier : E08 cite E04 en vérification alors que E06 la clôture avant (réclamation de remplacement utilisée). E01 cite BBR pour un client dont le titulaire n'existe que chez APT. E16 rejoué sur RCL-00009 après la réaffectation de E07. E10 : le nombre d'avis dépend des comptes qui détiennent le droit de réaffectation.
- E12 : suppression de « Logistique » par l'API non jouée (refusée par l'environnement d'exécution, l'écran l'empêche). E07 : remise à zéro d'une escalade déjà posée non vérifiée. Moyenne de délai affichée « 0 h » pour des clôtures de quelques minutes.

**Partie F**

- F07 : libellé « Taux de conversion » sans « des affaires ». F21 : « Carnet en mois » de 4153,5 mois pour Karim Lahlou (arithmétiquement exact, peu lisible). F06 : l'attendu à date varie de quelques centimes entre deux lectures (prorata à la seconde).
- F11 : une seconde affaire estimée (AFF-00010-2026) non citée par le cahier. F14 : FAC-00011-2026 du projet « RECETTE H renforcement » facturée à un client de démonstration (Agdal Hôtellerie SA), donnée d'une autre partie.
- F19 : l'affichage figé d'une photo d'une date passée et la limitation du technico-commercial aux clients tenus alors n'ont pas pu être vérifiés (une seule photo, datée du jour).

## Après correction

Contre-recette du 2026-12-14 par Dev Rubis, sur https://progixx.bacybrains.com, version déployée : commit f285a0c. Cas joués à l'écran (Playwright) et par l'API avec les comptes de chaque cas, sauf mention.

| Réf. | Date de rejeu | Testeur | Résultat | Version | Commentaire |
|---|---|---|---|---|---|
| AN-01 | 2026-12-14 | Dev Rubis | OK | f285a0c | OK. A06, A12, A13, D20 rejoués à l'écran, fiche ouverte sans com_tableau (comptabilite.client, khadija.senhaji, fonctions RECETTE R com_tiers seul et com_prospects seul). |
| AN-02 | 2026-12-14 | Dev Rubis | OK | f285a0c | OK. 6 écrans à 390 px, valeurs des cartes visibles, 0 cellule hors écran. |
| AN-03 | 2026-12-14 | Dev Rubis | OK | f285a0c | OK. Sélecteur de clients du portefeuille d'omar.bennani, RCL-00018 (E03) et RCL-00019 avec affaire (E17) créées à l'écran. |
| AN-04 | 2026-12-14 | Dev Rubis | OK | f285a0c | OK. responsable.production ouvre liste et fiche, formulaire de traitement présent. |
| AN-05 | 2026-12-14 | Dev Rubis | OK | f285a0c | OK. Noms et dates des trois intervenants affichés sur la carte du compte ouvert. |
| AN-06 | 2026-12-14 | Dev Rubis | OK | f285a0c | OK. Signe conservé, message de l'API affiché, rien d'enregistré (Carnet et fiche d'affaire). |
| AN-07 | 2026-12-14 | Dev Rubis | OK avec réserve | f285a0c | OK avec réserve. Photo passée figée (3 582 582,24 DH). Photo de la date du jour non rejouable pour l'instant. |
| AN-08 | 2026-12-14 | Dev Rubis | KO | f285a0c | KO. Colonne « Devis signé » encore hors du cadre à 1400 px : correctif insuffisant. |
| CR-01 | 2026-12-14 | Dev Rubis | Application OK, cahier à reformuler | f285a0c | Application corrigée (message au lieu du lien mort, OK). Cahier toujours à reformuler. |
| CR-05 | 2026-12-14 | Dev Rubis | Application OK, cahier à mettre à jour | f285a0c | Application corrigée (recherche sur la description, OK). Cahier à mettre à jour. |
| CR-06 | 2026-12-14 | Dev Rubis | Inchangé (non rejoué) | f285a0c | Inchangé, non rejoué : décision à prendre sur le cahier ou la règle. |
| CR-02 | 2026-12-14 | Dev Rubis | Inchangé (non rejoué) | f285a0c | Inchangé, non rejoué : cahier à corriger. |
| CR-03 | 2026-12-14 | Dev Rubis | Inchangé (non rejoué) | f285a0c | Inchangé, non rejoué : cahier à préciser. |
| CR-04 | 2026-12-14 | Dev Rubis | Inchangé (non rejoué) | f285a0c | Inchangé, non rejoué : cahier à préciser. |
| COM-A16 | 2026-12-14 | Dev Rubis | Toujours bloqué | f285a0c | Non rejoué, données de démonstration partagées. |

Non-régression : A01, A04 et A05 rejoués (menu, pages refusées, masquage des coordonnées), sans écart.

Remarques de la contre-recette, hors cas :

- B17 : le message 409 garde la phrase « Ouvrez sa fiche plutôt que d'en créer une nouvelle. » même quand la fiche n'est pas accessible, suivie de la nouvelle phrase d'affectation : lisible mais contradictoire.
- A20 : sur téléphone, la carte « Total » du Carnet et du Recouvrement affiche une liste d'intitulés sans valeur pour les colonnes vides (cosmétique).
- F19 : photo du jour non rejouable (voir la ligne du cas) ; à refaire le lundi après 5 h, quand la photo du jour existera.
- Captures : /tmp/claude-0/-home-claude/7c41b727-4772-5ac0-a7b9-6c86f13cc69f/scratchpad/recette-com/r/shots/ (cartes-*.png pour A20, e03-*, e04-*, devis-signe-1400-clip.png, c21-*, f19-*).

## Données créées par la recette

Toutes préfixées `RECETTE` (fonction « RECETTE A Consultation commerciale », comptes recette.a et recette.tc, prospects, fiches, affaires AFF-00012 à AFF-00020-2026, projets BBR-2026-00017 à 00020, devis DEV-00027 à 00031-2026, commandes CMD-00012 à 00014-2026, factures, encaissements, réclamations RCL-00005 à RCL-00017-2026). Le détail figure en tête de chaque fichier de partie. Contre-recette (préfixe RECETTE R) : fonctions « RECETTE R Tiers seuls » et « RECETTE R Prospects seuls », comptes recette.r1 et recette.r2, prospect « RECETTE R Promotion », affaire AFF-00021-2026 (ratée puis rouverte), concurrent « RECETTE R Concurrent », réclamations RCL-00018 et RCL-00019-2026. Aucune donnée de démonstration n'a été supprimée ; les valeurs de paramétrage modifiées ont été rétablies (délais de réclamation, objectif d'Omar Bennani, prévision de janvier 2027, CA historique 2023).
