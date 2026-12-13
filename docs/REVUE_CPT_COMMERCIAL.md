# Revue critique de la spécification « Activité commerciale dans PROGIX »

Revue de CPT Atlas (conseiller), 2026-12-13. Document revu : `docs/PROPOSITION_COMMERCIAL.md` (Expert Bastion, 509 lignes).
Sources relues : Accroch' (`prisma/schema.prisma`, `src/lib/`, actions et pages de `src/app/(app)/`, `src/app/rapport/route.ts`, README, `docker-compose.progix.yml`) et PROGIX (CLAUDE.md, BUSINESS_RULES.md, FONCTIONS_DYNAMIQUES.md, DECISIONS.md, `Contracts.cs`, `Droits.cs`, `ControleDroits.cs`, `Roles.cs`, `Program.cs`, modules Facturation, Négoce, Devis, Partenaires, Projets, Identity, `web/src/lib/nav.ts`, `web/src/app/(app)/layout.tsx`).

Rien n'a été compilé ni exécuté : la revue est une lecture du code et des documents.

## 1. Verdict

**Validé avec réserves.**

L'inventaire d'Accroch' est fidèle et presque complet, le principe (un module `Commercial` qui lit Devis, Facturation et Négoce par contrats, sans double saisie) est le bon, et les contrats et écrans cités comme « existants » existent bien, à trois exceptions près (section 4). La spécification ne peut pourtant pas partir en développement telle quelle :

- les liens financiers contiennent des doubles comptes et une contradiction non signalée avec BUSINESS_RULES ;
- le découpage dit « parallèle » fait écrire plusieurs agents dans les mêmes fichiers ;
- dix décisions métier conditionnent le schéma et les droits du lot 0, qui ne se refait pas (une seule migration initiale, catalogue version 9 posé une fois).

Les sept réserves bloquantes ci-dessous sont à lever dans la spécification avant de lancer le lot 0.

## 2. Réserves bloquantes

### B1. CA : contradiction avec BUSINESS_RULES 10, et trois imprécisions qui faussent les totaux

- BUSINESS_RULES 10 (décidé, confirmé le 2026-12-13) : le chiffre d'affaires se calcule en **TTC**, et « les ventes directes ne sont pas additionnées au chiffre d'affaires de la post-tension : deux séries d'indicateurs distinctes ». La spécification propose un CA **HT**, Facturation et Négoce **additionnés** (3.4). Le point 8.1 ne soumet au client que « HT ou TTC » ; le cumul des deux séries, lui, est présenté comme acquis. Il doit être décidé et inscrit dans DECISIONS.md, et les deux CA de PROGIX doivent porter des libellés différents à l'écran (« CA commercial HT » et « CA facturé TTC »), sinon la direction verra deux chiffres sous le même nom.
- **Factures d'acompte** (Facturation) : `Facture.TotalHT` d'une facture de livraison inclut l'acompte déjà facturé ; le montant propre est `NetHT` (`TotalHT` moins `AcompteDeduit`). Le contrat `IChiffreAffairesClients` dit seulement « HT » : avec `TotalHT`, l'acompte des anciennes factures est compté deux fois. Imposer `NetHT`.
- **Date des avoirs** : les tableaux de bord existants rattachent l'avoir à la période de sa facture (`Indicateurs.ChiffreAffaires`, et l'équivalent en post-tension). Le contrat proposé donne « une ligne par facture et par avoir » avec sa date, donc l'avoir à sa propre date. Les deux conventions donnent des CA mensuels différents ; le critère de fin du lot 9 (« totaux égaux à ceux des factures de la période ») est donc ambigu. À trancher (décision D1).
- **Attribution au commercial** : la spécification retient « commercial de l'affaire, sinon titulaire du client à la date de facture » et oublie le troisième candidat, qui existe déjà : `Projet.CommercialId`, repris sur chaque devis (BUSINESS_RULES 4). Si le commercial du projet diffère de celui de l'affaire, deux écrans de PROGIX attribueront la même vente à deux personnes. Et le CA des clients sans titulaire doit apparaître sur une ligne « Non affecté », sinon la somme par commercial ne retombe pas sur le total.

### B2. Cessions entre sociétés : exclues du CA seulement, doubles comptes ailleurs

Pour un projet d'une autre activité porté par AFRICA PT, PROGIX crée de lui-même une commande et un bon de livraison de BECOMAR à la fiche AFRICA PT, puis une facture de cession (BUSINESS_RULES 4 et 14). La spécification n'exclut les cessions que du CA (3.4). Telles que décrites, `ICarnetVentes` et `ICreancesClients` les remontent :

- carnet : le même marché compté deux fois (devis validé du projet APT, plus la commande CMD de cession BBR) ;
- balance âgée : une créance de BECOMAR sur AFRICA PT, avec alerte de plafond sur une société du groupe ;
- règlements « recouvrés 7 jours » et portefeuille de clients : même défaut.

Les quatre contrats de lecture doivent exclure la fiche « société du groupe » (`PartenaireFiche.EntiteGroupe`, existant), ou la marquer pour que Commercial l'écarte. À écrire dans 2.2 et 3.4, avec un test par contrat.

### B3. Impayés : double compte dans la balance et « régularisé » déconnecté de la réalité

- Dans Accroch', le total d'une ligne de balance est la somme des sept tranches, des impayés et des BL non facturés, et c'est ce total qui est comparé au plafond. Dans PROGIX, un chèque retourné annule le règlement : la facture redevient due et **figure déjà dans les tranches d'âge**. La colonne « impayés » ne peut donc plus s'additionner : elle devient un « dont impayés ». La spécification (3.4) ne le dit pas.
- La table `suivis_impayes` fait marquer « régularisé » à la main, alors que dans PROGIX la régularisation est un fait vérifiable : un nouveau règlement qui solde la facture. Le marquage manuel peut dire « régularisé » sur une facture toujours ouverte, ou l'inverse. Soit l'état se déduit (impayé régularisé quand les factures ou dalles concernées sont soldées), soit le marquage est refusé tant que le reste n'est pas à zéro. Décision D15, à prendre avant le lot 0 puisque la table en dépend.
- La famille de chemin `commercial/recouvrement/impayes/{source}` n'est déclarée par aucun `IEntitesPieces` : un compte limité à une société pourrait régulariser un impayé de l'autre. Contrôle à faire dans le point d'accès (`RefusEntite`).

### B4. Balance âgée : la « fiche 360° » ne peut pas servir d'étalon, et la date de situation passée n'est pas calculable

- `/api/clients/{id}/synthese` ne couvre que la **post-tension**, client par client, projet par projet (`Paiements.SituationAsync`, un appel à `IDevisLookup` par projet). La balance commerciale couvre aussi le Négoce et tous les clients. Les critères de fin des lots 2 et 10 (« identique à la fiche 360° », « balance égale au total des restes de la fiche 360° ») sont faux dès qu'un client a une vente directe, et le calcul de la fiche 360° ne se réutilise pas tel quel pour toute la base (coût en requêtes). Le lot 2 doit s'appuyer sur `Imputation.Imputer` (existant, sans devis) et se comparer à `IEncoursProjet` et à la liste des factures, pas à la fiche 360°.
- « Balance calculée à la date demandée » (2.3) : les règlements, annulations, retours et avoirs sont lus dans leur état d'aujourd'hui. Recalculer la situation d'une date passée demanderait de rejouer l'imputation à cette date, ce qu'aucun module ne sait faire. Accroch' gardait une photo par date de situation. Proposition : balance du jour seulement, plus une photo hebdomadaire enregistrée par la tâche de fond (table à prévoir au lot 0) si le client veut comparer dans le temps (décision D14).
- Règle à écrire : un reste négatif (trop-perçu) vaut zéro dans la balance ; les effets non échus restent dus (comme dans PROGIX) et gagnent à être montrés en « dont effets en portefeuille ».

### B5. Les lots « parallèles » écrivent dans les mêmes fichiers

Conflits certains, relevés fichier par fichier :

| Fichier | Lots qui l'écrivent en même temps | Cause |
|---|---|---|
| `docs/BUSINESS_RULES.md` | tous les lots | Section 6 : « chaque lot met à jour BUSINESS_RULES.md, section Activité commerciale ». Six agents du premier palier modifient la même section. |
| `CommercialModule.cs` | 5, 6, 7, 8, 9, 10, 16 | Chaque lot doit y enregistrer ses services (`ISuiviAffaires`, `IReaffectationEntite`, `IEntitesPieces`, `IContexteFichiers`, tâches Hangfire). Le lot 0 ne peut pas enregistrer des classes qui n'existent pas encore. |
| `CommercialDbContextModelSnapshot.cs` | 5, 6, 8 puis 7, 9, 10 | Toute colonne oubliée demande une migration, et deux migrations parallèles se heurtent dans l'instantané. La consigne « vérifier qu'aucun autre lot n'en ajoute » ne tient pas entre agents autonomes. |
| `ControleDroits.cs` | 0, puis tout lot qui ajuste une route | Les règles par chemin figent toutes les routes au lot 0 ; la moindre route ajoutée ou renommée rouvre le fichier. |
| `web/src/app/(app)/layout.tsx` | 13, 14 | Les pastilles du menu (validations, réclamations hors délai) se chargent là (`/a-traiter`). Le fichier n'est attribué à aucun lot. |
| Types et composants communs des écrans | 11, 12, 13, 14, 15 | Aucun fichier commun prévu (types des fiches, affichage d'une coordonnée masquée, choix d'un tiers ou d'un commercial) : chaque lot les réinventera ou les créera au même endroit. |
| `Contracts.cs` | 0, puis 1, 2, 3, 4 | Les signatures ne sont décrites qu'en prose (2.2). Les lots 1 à 4 découvriront des champs manquants et voudront retoucher le fichier. |

Dépendances fausses ou manquantes dans 6.2 :

- **Lot 6 dépend du lot 5**, pas seulement du lot 0 : une affaire porte une fiche commerciale, la règle « un TC ne crée pas d'affaire sur le client d'un autre » lit le portefeuille, la création de projet depuis l'affaire déclenche le rattachement (`Rattachement.cs`, lot 5), et le masquage du décideur et des prescripteurs utilise `Masquage.cs` (lot 5).
- **Lots 9 et 10 se tiennent l'un l'autre** : la visibilité du carnet (lot 10) divise par le CA moyen (lot 9) ; le tableau de bord et le rapport Excel (lot 9) affichent la balance âgée, les créances à plus de 60 jours, le recouvré de la semaine et le carnet (lot 10), ainsi que les validations (lot 7) et les réclamations hors délai (lot 8).
- **Lots 7 et 8 ont besoin du service d'avis** (création d'une notification pour une personne ou pour les détenteurs d'un droit), que la spécification range dans le lot 7 (`AvisEndpoints`). Le lot 6 en a besoin aussi (avis « tous les devis rejetés »).
- **Lot 1** : `IPartenairesLookup.ClientsAsync` doit connaître les clients des projets. La spécification écrit « via `IProjetsLookup` déjà connu du module » : c'est inexact, le module Partenaires n'utilise pas `IProjetsLookup`, et ce contrat n'a aucune méthode qui liste les clients de tous les projets (seulement `ParClientAsync` pour un client). Il faut une méthode nouvelle dans `IProjetsLookup` et son implémentation dans le module **Projets**, qui n'apparaît dans aucun lot.

### B6. Droits : trois règles de la spécification ne s'expriment pas dans le mécanisme actuel

`ControleDroits` associe un chemin à **une** fonctionnalité et déduit le niveau de la méthode HTTP (lecture : consultation ; écriture : modification ; DELETE : suppression). Or :

- « `/api/commercial` fermé à qui n'a aucun droit commercial » suppose une règle sur 22 fonctionnalités à la fois : le type `Regle` ne sait pas le dire.
- **Circuits** : la comptabilité client (`com_tiers` en consultation) doit écrire sur `/tiers/{id}/ouverture`, le responsable administratif aussi (revue), le directeur commercial sur `/plafonds`. Rangées sous `com_tiers`, ces écritures exigent le niveau modification et seront refusées par le contrôle par chemin avant même d'atteindre le point d'accès.
- **Responsable désigné d'une réclamation** : « quelle que soit sa fonction » (4.3). Les six services d'Accroch' sont Logistique, Production, Commercial, Facturation, Bureau d'études et Qualité. Un responsable de production, un ingénieur ou un comptable désigné n'a pas `com_reclamations` dans la matrice 4.4 : il ne verra ni le menu ni la fiche, et son `POST /traiter` sera refusé par le contrôle par chemin.

Modifier le cœur de `UseControleDroits` pour ces cas fait courir un risque de régression à toute l'API. Correction proposée : une seule règle large dans `ControleDroits.cs` n'est même pas nécessaire ; le groupe `/api/commercial` se protège dans le module par `.Exige(condition, message)` (existant), chaque fichier de points d'accès posant ses propres conditions. `ControleDroits.cs` ne reçoit alors rien, ou une liste figée très courte, et n'est plus un fichier partagé entre lots.

### B7. Décisions qui conditionnent le schéma et les droits du lot 0

Le lot 0 pose en une fois la migration initiale, les cinq fonctions et la matrice version 9 (« ajoutées une seule fois »). Dix décisions de la section 8 de cette revue changent ces éléments (D1, D2, D6, D7, D8, D9, D12, D13, D15, D17). Elles doivent être tranchées par le client avant le lot 0, et non « reprises avec la proposition par défaut ». La plus lourde n'est pas dans la spécification : **plafond de crédit, code client, conditions de paiement, assurance crédit et commercial titulaire sont-ils propres à chaque société ?** BECOMAR et AFRICA PT sont deux sociétés, deux comptabilités, deux encours. La spécification en fait des champs uniques de la fiche commune (3.5) tout en filtrant les créances par société : l'alerte « plafond dépassé » comparerait alors le plafond d'une société aux créances de l'autre, ou des deux.

## 3. Complétude par rapport à Accroch'

Vérifié présent et fidèle : entités, pipeline et ses dates, clôture ratée, concurrents, entonnoir et formules (`stats.ts`), import de prospects (colonnes, doublons, non affectés, commentaire en note), masquage, ouverture de compte et plafond (étapes, refus, code unique, avis d'office du DC), réclamations (quatre étapes, relances, escalade unique par échéance, réaffectation), carnet, objectifs, CA prévu par région et décade, suivi réalisé et prévu, CA sur cinq ans et son export, rapport Excel à deux onglets, tableau de bord et redirections des services supports, validations et notifications.

Oublis ou écarts à corriger :

| # | Élément d'Accroch' | Constat |
|---|---|---|
| C1 | Destinataires des notifications | 1.3 dit seulement « créées par les circuits ». Accroch' notifie par **rôle** et par personne, événement par événement (réclamation créée : le responsable ; traitement visé : la Qualité ; renvoi : le responsable ; clôture : l'auteur et le commercial du client ; ouverture demandée, étape suivante, refus, compte ouvert ; plafond demandé, avis, décision). La table des événements et des destinataires manque, ainsi que la règle de remplacement du rôle (« toutes les personnes qui ont le droit X », par `IUtilisateursLookup.AvecDroitAsync`, existant) et la règle de société (un compte limité n'est pas prévenu pour l'autre société). |
| C2 | Qui est masqué | 1.3 écrit « masqués aux TC ». Dans le code (`voitCoordonnees`), seuls la direction et le secrétariat voient : technicien, Qualité, logistique, ressources et comptabilité sont masqués aussi. La matrice 4.4 ouvre `com_coordonnees` à CCLI, RA, CP et ADM : c'est cohérent avec leurs droits sur les partenaires de PROGIX, mais c'est un élargissement à signaler au client, pas une reprise. |
| C3 | Compléter une coordonnée manquante | Après rattachement, les coordonnées vivent sur la fiche partenaire, et le TC n'a pas le droit `clients`. `IPartenairesEcriture` ne prévoit que `CreerAsync` et `AjouterContactAsync` : il manque l'écriture d'un téléphone ou d'un courriel vide (`CompleterCoordonneesAsync`), sans quoi la règle d'Accroch' disparaît pour tous les clients rattachés. |
| C4 | Périmètre des réclamations | `filtreReclamations` : le TC voit celles de ses clients **ou** qu'il a enregistrées ; un autre service voit celles dont il est responsable **ou** qu'il a enregistrées. La spécification dit « selon le périmètre » sans reprendre ces deux règles. |
| C5 | Qui saisit une réclamation | Accroch' : secrétariat, TC, manager, DC, DG, admin. La matrice donne `com_reclamations` en modification à RQ et RL, qui pourraient donc en créer. Leur donner la consultation, le traitement restant ouvert au responsable désigné. |
| C6 | Traces dans la chronologie | Création et clôture d'une réclamation, changement de statut prospect : Accroch' écrit une note dans la chronologie du client. Non repris. |
| C7 | Échéance d'une réclamation | 3.4 : « échéance = réception du délai », phrase incomplète. Accroch' : échéance = date d'enregistrement plus le délai ; recalculée au renvoi en traitement et à la réaffectation. À écrire ainsi (ou décider de partir de la date de réception). |
| C8 | Carnet, affaire accrochée sans commande saisie | Accroch' compte le **CA estimé** quand le montant commandé est vide (rapport : `montantCommande ?? caEstime`). La spécification compte zéro et affiche « à relier » : le carnet et la visibilité baisseront le jour de la bascule. Décision D16. |
| C9 | Régularisation des impayés | Accroch' : admin, DC, DG et comptabilité. Matrice : CCLI et RA, pas le directeur commercial. À aligner ou à justifier. |
| C10 | Gestion des comptes par le directeur commercial | Accroch' : admin et DC créent les comptes, fixent rôle et région. Spécification : chef de projet et directeur seulement (4.2). Le DC garde la région par `com_parametres`, mais voir C11. Décision D20. |
| C11 | Paramètres commerciaux inaccessibles au DC | L'onglet « Commercial » est placé dans Paramétrage (5.1), page que le menu n'ouvre qu'avec le droit `parametrage`. Le DCOM a `com_parametres` mais pas `parametrage` : il ne peut pas ouvrir son onglet. Placer la page sous `/commercial/parametres` ou l'ouvrir par `OU` dans `nav.ts`. |
| C12 | Export des prospects | L'export CSV réservé à la direction disparaît (2.3) au motif qu'il servait à PROGIX. Il servait aussi d'extraction de la base de prospects : à garder en export Excel de la liste filtrée, ou à faire confirmer par le client. |
| C13 | Arrêt d'Accroch' | Accroch' est déployé à côté de PROGIX (`docker-compose.progix.yml`, même réseau, même Caddy). Aucun lot ne traite la bascule : date, lecture seule, redirection, archivage de la base, retrait du conteneur. La configuration de déploiement ne se touche que sur demande explicite : à prévoir comme lot à part, décision D19. |

## 4. Justesse des liens avec PROGIX

### 4.1 Affirmations vérifiées exactes

`IPartenairesLookup` (cinq méthodes citées), `IUtilisateursLookup.ParQualiteAsync` et `AvecDroitAsync`, `IDevisLookup.ValidesAsync` (avec `NetHT` et `TotalTTC`), `IProjetsStatut.DefinirCommercialSiAbsentAsync`, `IReaffectationEntite`, `IEntitesPieces`, `IContexteFichiers`, `IntercepteurChangements`, `Encaissement.RetourneImpaye` et `RetourneLe`, `PaiementClient` du négoce (sans retour impayé, donc bien à ajouter), `DocumentVente` de type `commande`, `/api/notifications/etapes`, `components/notifications.tsx`, `components/filtres-societe.tsx`, `clients/import.tsx`, `clients/partenaire-sheet.tsx`, `scripts/donnees-demo.py` et sa fonction `partie`. Le préfixe `REC` est bien pris par les reçus : `RCL` est justifié. `IdentitySeeder` ajoute seul les fonctions de `FonctionsAjoutees` et crée seul un compte de démonstration par fonction de `Roles.All` : la section 4.5 est exacte et le lot 0 n'a pas à toucher le module Identity.

### 4.2 Affirmations inexactes ou fragiles

| # | Point | Constat dans le code |
|---|---|---|
| L1 | `ClientsAsync` « via `IProjetsLookup` déjà connu du module » | Faux, voir B5. Module Projets à ajouter au lot 1. |
| L2 | Formulaire `projets/nouveau` (lot 12) | Ce chemin n'existe pas. La création d'un projet est un panneau (`projets/projet-sheet.tsx`) ouvert par `projets/page.tsx` avec `?nouveau=1`. Et « à l'enregistrement, l'écran ajoute le lien » demande de modifier le comportement après enregistrement du panneau, pas seulement de « lire des paramètres ». Prévoir le cas où le projet est créé et où le lien échoue. |
| L3 | `DefinirCommercialSiAbsentAsync` | La méthode est une reprise unique : elle n'agit que si `CommercialRepris` est faux et pose ce drapeau. Un projet dont le commercial a été retiré après reprise ne sera jamais renseigné. Ajouter une méthode dédiée à `IProjetsStatut` plutôt que détourner celle-ci. |
| L4 | Doublon de prospect « via `RechercherAsync` » | C'est une recherche de texte, pas un contrôle de doublon. La règle de PROGIX (nom sans accents, casse ni ponctuation, téléphone sur neuf chiffres) vit dans le point d'accès `/api/partenaires/doublons-probables`, pas dans un contrat. À exposer par `IPartenairesEcriture` au lot 1. |
| L5 | « Devis lié envoyé » en vente directe | Un devis de vente n'a pas d'état « envoyé » (`ouvert`, `accepte`, `refuse`, `annule`). Seule la signature marque sa remise au client. Écrire : devis de vente signé, ou laisser « devis remis » manuel en vente directe. |
| L6 | Commande de vente « issue d'un devis » | Une commande se crée aussi **sans devis** (`POST /api/negoce/commandes`). `CommandeVenteCreeeAsync(devisVenteId, commandeId)` doit accepter un devis nul, et le lien a posteriori doit proposer les commandes. |
| L7 | Retours en arrière | Rien n'est prévu quand la pièce recule : devis validé rejeté (permis à tout état, le projet repasse « Créé »), devis remplacé par une variante, devis rejetés d'office à la validation d'un autre (ils ne doivent pas produire d'avis « tous rejetés »), commande de vente annulée ou **supprimée** (suppression physique permise sans BL ni facture : le lien pointe dans le vide), projet supprimé puis restauré, dalles extraites vers un nouveau projet, client du projet modifié. `ISuiviAffaires` n'a que quatre événements, tous « vers l'avant ». |
| L8 | « Concrétisée quand livré ≥ commandé » | En post-tension, le BL porte la surface de la **commande usine**, qui peut différer de celle du devis : le livré valorisé peut rester à 98 % ou dépasser 100 % sans que tout soit livré. Critère plus sûr : toutes les dalles ou zones du devis validé ont un bon non annulé (et toutes les lignes de commande de vente sont livrées). Décision D16. |
| L9 | Commandé « TTC » | 2.1 cite « commandé = somme TTC des devis validés ». Le carnet d'Accroch' est en HT (CA estimé HT, reliquat, visibilité en mois de CA HT). Écrire que carnet, prévisions et visibilité sont en HT (`DevisValide.NetHT`, `DocumentVente.TotalHT`) et que balance et plafond sont en TTC. |
| L10 | Avancement poussé par `ISuiviAffaires` | Devis et Commercial ont deux bases de contexte distinctes : un appel perdu (panne « journalisée ») laisse l'affaire fausse pour toujours. Faire de la lecture (`IPiecesAffaire`) la source de vérité, recalculée à l'ouverture de l'affaire et par la tâche quotidienne ; l'appel poussé n'est qu'un accélérateur. |
| L11 | Type « Maître d'ouvrage » | Un partenaire n'a qu'**un** type. Le maître d'ouvrage est souvent le client lui-même (promoteur), déjà « client final ». Le projet PROGIX porte d'ailleurs un `ProprietaireId` choisi sans contrainte de type, et `RolesPartenaire` n'a pas de rôle maître d'ouvrage. Un nouveau type touche aussi la trame d'import, les compteurs et `clients/types.ts`. Voir D12. |
| L12 | Affaire et projet, deux fois les mêmes données | Après le lien, ville, adresse, surface, architecte, BET et BCT existent sur l'affaire et sur le projet, sans règle de synchronisation. Écrire laquelle fait foi (proposition : le projet, lu par `IProjetsLookup.IntervenantsAsync`, existant ; l'affaire garde sa copie d'avant le lien). |
| L13 | `VoitMontants` des nouvelles fonctions | `Policies.RolesDevis` se déduit de `Roles.All.VoitMontants` et sert encore à `Habilitations` (anciennes règles, reprises et tests). Marquer DCOM, MCOM et CCLI « voit les montants » les y ajoute : vérifier `HabilitationsTests` et `DroitsTests`. « Ses chiffres » (TC) n'est pas une valeur du booléen : écrire `false`. |
| L14 | Synthèse d'un client | BUSINESS_RULES 1 : la synthèse d'un client reste complète pour un compte limité à une société. La spécification filtre CA et créances par société pour ces comptes. Ce n'est pas le même écran, mais l'écart doit être écrit comme une règle voulue. |

## 5. Architecture et découpage

### 5.1 Lot 0

Bien pensé dans son principe (tout le partagé d'abord), mal délimité dans les faits. À ajouter au lot 0 :

- `Progix.Api.csproj` et `Progix.Tests.csproj` (références au nouveau module), `InternalsVisibleTo` dans le csproj du module : absents de la liste des fichiers.
- **Une classe vide par service**, déjà enregistrée dans `CommercialModule.cs` : implémentations de `ISuiviAffaires`, `IReaffectationEntite`, `IEntitesPieces`, `IContexteFichiers`, tâches `EscaladeReclamations` et recalcul quotidien (enregistrées dans `InitializeAsync`, référence Hangfire dans le csproj). Les lots suivants remplissent des fichiers, plus jamais `CommercialModule.cs`.
- **Services transverses du module** : périmètre (qui voit quelle fiche, quelle affaire, quelle réclamation), masquage, création d'avis, résolution de la société. Ils sont utilisés par les lots 5 à 10 et ne peuvent pas appartenir au lot 5 ou 7.
- Implémentations nulles des contrats appelés par d'autres modules (`ISuiviAffaires`), et consommation par `IEnumerable<>` des contrats à deux implémentations (`IChiffreAffairesClients`, `ICreancesClients`, `IPiecesAffaire`), pour que tout compile à chaque palier.
- **Signatures exactes** des nouveaux contrats (méthodes et enregistrements, champ par champ), écrites dans la spécification et relues avant le lot 0 : c'est le seul moyen de geler `Contracts.cs`.
- Entités décrites **colonne par colonne** (types, nullité, index, unicité) : une liste en prose par table ne suffit pas à une migration unique que six lots vont utiliser.
- Valeurs de départ des listes et paramètres (au démarrage du module), point d'accès `/api/commercial/a-traiter` vide et son appel dans `layout.tsx`, fichier de types et composants communs des écrans (`commercial/commun/`).
- Si la réserve B6 est suivie, `ControleDroits.cs` sort du lot 0.

Le lot 0 devient gros. Le couper en deux agents qui ne se croisent pas : **0a** noyau partagé (`Roles.cs`, `Droits.cs`, `Contracts.cs`, tests du noyau, `nav.ts`, `layout.tsx`) et **0b** module (projet, entités, migration, services vides, enregistrements, valeurs de départ). Puis une **revue du lot 0 par le conseiller** avant d'ouvrir le premier palier : tout le reste en dépend.

### 5.2 Règles de travail à ajouter pour les lots parallèles

1. Aucun lot ne modifie `BUSINESS_RULES.md`, `PROGRESS.md`, `NEXT_STEPS.md`, `DECISIONS.md` ni `README.md`. Chaque lot écrit ses règles dans `docs/commercial/regles-lot-N.md` ; le coordinateur les fusionne à la fin de chaque palier.
2. Fichiers gelés après le lot 0 : `Contracts.cs`, `Droits.cs`, `Roles.cs`, `Program.cs`, `CommercialModule.cs`, `CommercialDbContext.cs`, `nav.ts`, `layout.tsx`. Un besoin de changement se demande au coordinateur, qui le fait seul entre deux paliers.
3. Une migration du schéma `commercial` ne se crée que par le coordinateur, entre deux paliers.
4. Chaque lot livre sa liste de fichiers touchés ; un fichier hors de sa liste est un motif de rejet.
5. Un agent par arbre de travail git (worktree), fusion par le coordinateur.

### 5.3 Ordre corrigé

```
0a noyau · 0b module (en parallèle), puis revue du lot 0
Palier 1 : 1 Partenaires (+ Projets) · 2 Facturation · 3 Négoce · 4 Devis · 8 Réclamations · 16 Paramètres
Palier 2 : 5 Prospects et fiches
Palier 3 : 6 Affaires · 7 Crédit · 11 Écrans prospects · 14 Écrans réclamations
Palier 4 : 9a CA, objectifs, statistiques · 12 Écrans affaires · 13 Écrans crédit
Palier 5 : 10 Carnet et recouvrement
Palier 6 : 9b Tableau de bord et rapport Excel · 15a Écrans objectifs et CA · 15b Écrans carnet et recouvrement
Palier 7 : 15c Écran tableau de bord · 17 Données de démonstration
Ensuite : 18 Reprise (si décidé) · 19 Arrêt d'Accroch'
```

Le lot 9 est coupé en deux (9a avant le carnet, 9b après), ce qui casse la boucle 9 et 10. Le lot 15 est coupé en trois, il réunissait six écrans dont deux grilles de saisie.

### 5.4 Classement Simple ou Complexe

| Lot | Spécification | Avis | Motif |
|---|---|---|---|
| 0 | Complexe | Complexe, à couper en 0a et 0b | Voir 5.1. |
| 1, 2, 3 | Complexe | D'accord | Le lot 3 est le plus chargé (migration, écran, quatre contrats, appel sortant) : à surveiller. |
| 4 Devis | Simple | **Complexe** | Il touche la validation des devis, cœur de la post-tension : validation unique, rejets d'office, devis remplacé, rejet d'un devis validé, expiration. Le risque est de casser l'existant, pas d'écrire le neuf. |
| 5, 6, 9, 10 | Complexe | D'accord | |
| 7 Crédit | Simple | Simple, si périmètre et avis sont au lot 0 | Sinon Complexe. |
| 8 Réclamations | Simple | Simple, même condition | Tâche de fond, société, fichiers joints, périmètre : seulement si le socle les fournit. |
| 12 Écrans affaires | Simple | **Complexe** | Vue par colonnes, orchestration de la création de projet et de devis de vente dans des écrans existants, cas d'échec du lien. |
| 11, 13, 14, 16, 17 | Simple | D'accord | Le lot 13 doit lister `commercial/tiers/[id]/` (il y ajoute des sections). Le lot 16 doit lister `parametrage/page.tsx` s'il reste dans Paramétrage. |
| 15 | Simple | Simple, coupé en trois | |

## 6. Rôles et droits

Cohérent avec les fonctions dynamiques : groupe nouveau, version 9, `FonctionsAjoutees`, qualité commercial, périmètre et pages d'arrivée suivent le modèle des versions 3, 4 et 7. Points à corriger :

1. **Fonctions réglées à la main** : au passage en version 9, une fonction déjà réglée dans « Fonctions et droits » (`ReglageManuel`) reçoit tout le groupe à « aucun ». La spécification le dit pour les fonctions créées, pas pour RA, RQ, RL, CP, ADM, IC et ING, dont dépendent la revue des ouvertures, la vérification Qualité et le carnet. En production, où ces fonctions ont sans doute été réglées, les circuits seraient muets. Ajouter une étape de mise en service : liste des fonctions réglées à la main et des droits à leur donner.
2. **Ingénieur en chef** : `com_affaires` en consultation, sans périmètre (IC n'est pas « seulement ses affectations »). Il verrait toutes les affaires, alors que 5.2 dit « affaires qu'ils étudient ». Écrire la règle dans le service de périmètre : sans autre droit commercial, on ne voit que les affaires dont on est le technicien d'étude, quel que soit le périmètre de la fonction.
3. **Technicien d'étude en lecture seule** : avec `com_affaires` en consultation, l'ingénieur ne peut ni cocher l'étude et l'offre ni écrire un compte rendu. Lui ouvrir ces deux écritures sur ses affaires, par condition dans le point d'accès.
4. **Circuits et responsable désigné** : voir B6.
5. **Le TC ne peut rien créer dans PROGIX** (aucun droit existant) : cohérent avec D8, mais alors le passage de l'affaire au projet repose sur un coup de téléphone à l'ingénieur. Ajouter une action « Demander l'étude » qui envoie un avis à qui affecte les ingénieurs (`etudes_affectation`), et faire trancher si le TC voit le PDF et le montant du devis de ses affaires.
6. **Recherche de projet par un TC** (lien a posteriori) : elle doit se limiter, côté serveur, aux projets du client de l'affaire et de sa société, sinon un TC sans droit `projets` parcourt les libellés de tous les projets.
7. **Sociétés** : affaires et réclamations portent une société, c'est correct. Demandes de plafond et ouvertures n'en portent pas, ce qui renvoie à D13. Un avis ne doit pas partir vers un compte limité à l'autre société.
8. **`com_validations`** : l'entrée « Validations » dépend de plusieurs droits ; `nav.ts` le permet par `OU`, à écrire explicitement.
9. **Matrice** : RQ et RL en consultation sur `com_reclamations` (C5) ; `com_impayes_regularisation` au DCOM ou justification (C9) ; `com_parametres` et page des paramètres (C11).

## 7. Corrections à apporter à la spécification, par section

| Section | Correction |
|---|---|
| 0 | Citer la contradiction avec BUSINESS_RULES 10 et la décision du 2026-12-12 à remplacer ; ajouter la bascule et l'arrêt d'Accroch'. |
| 1.2 | Tableau de bord : préciser que les indicateurs du TC et de la direction diffèrent (créances à plus de 60 jours ou prospects devenus clients). |
| 1.3 | Masquage : « à tous sauf la direction et le secrétariat » (C2). Notifications : table événement, destinataires (C1). Périmètre des réclamations (C4). Échéance (C7). Total de la balance = tranches + impayés + BL non facturés, comparé au plafond. Carnet : CA estimé pris à défaut de commandé (C8). |
| 2.1 | Ligne « commandé » : HT pour le carnet (L9). Ligne « créances » : la fiche 360° ne couvre que la post-tension (B4). Ligne « client » : corriger la mention de `IProjetsLookup` (L1). |
| 2.2 | Signatures exactes des contrats. Ajouter : méthode de `IProjetsLookup` listant les clients des projets ; `IPartenairesEcriture.DoublonsProbablesAsync` et `CompleterCoordonneesAsync` ; méthode dédiée pour le commercial du projet (L3) ; événements de recul dans `ISuiviAffaires` (L7) ; devis nul accepté pour une commande (L6) ; `NetHT` pour le CA ; exclusion des sociétés du groupe dans les quatre contrats (B2) ; table de photos de balance si D14 le demande. Revoir `suivis_impayes` selon D15. |
| 2.3 | « Balance calculée à la date demandée » : balance du jour (B4). « Saisie d'un impayé » : écrire que la colonne devient un « dont » (B3). Export des prospects (C12). |
| 3.1 | Entités colonne par colonne. Champs par société selon D13. `ControleDroits` : remplacer par `.Exige` dans le module (B6). `IEntitesPieces` : ajouter le contrôle de société sur la régularisation. Tâches de fond enregistrées au lot 0. |
| 3.2 | Doublon par le contrat de doublons, pas par la recherche (L4). Prospect personne physique : nature « autre » ou CIN, à écrire. |
| 3.3 | Retours en arrière (L7). Vente directe : signature au lieu d'« envoyé » (L5). Lecture comme source de vérité (L10). Critère de « concrétisée » (L8). Source de vérité après le lien (L12). Action « Demander l'étude ». |
| 3.4 | CA : `NetHT`, date des avoirs, cumul des deux séries, ligne « Non affecté », commercial du projet (B1). Balance : « dont impayés », reste négatif à zéro, effets en portefeuille (B3, B4). Carnet en HT. |
| 3.5 | Règle écrite sur l'écart avec la synthèse complète d'un client (L14). Société des demandes de plafond et des ouvertures (D13). |
| 3.6 | Règle de société des avis. Écriture d'une coordonnée manquante après rattachement (C3). |
| 4.1 | `VoitMontants` : booléen, TC à faux (L13). |
| 4.3, 4.4 | Corrections de la section 6 de cette revue, points 2, 3, 4, 8 et 9. Étape de mise en service pour les fonctions réglées à la main. |
| 5.1 | Fichier commun des écrans ; `projets/projet-sheet.tsx` et `projets/page.tsx` au lieu de `projets/nouveau` ; page des paramètres (C11). |
| 5.2 | `OU` pour Validations ; appel des pastilles dans `layout.tsx`. |
| 6.1 | Lot 0 selon 5.1 ; lot 1 avec le module Projets, `clients/types.ts` et la trame d'import si D12 crée un type ; lots 4 et 12 en Complexe ; lots 9 et 15 coupés ; dépendances corrigées ; critères de fin des lots 2 et 10 réécrits (B4) ; retrait de « met à jour BUSINESS_RULES.md » de chaque lot ; nouveau lot 19 (arrêt d'Accroch'). |
| 6.2 | Ordre de 5.3 et règles de 5.2 ; retirer la phrase « après avoir vérifié qu'aucun autre lot n'en ajoute une ». |
| 7 | Ajouter aux données de démonstration : un projet APT d'une autre activité livré (cession) pour prouver l'absence de double compte ; une ancienne facture d'acompte ; un avoir partiel et un avoir total ; un devis validé puis rejeté sur une affaire accrochée ; une commande de vente sans devis. |
| 8 | Remplacer par la liste de la section 8 de cette revue (20 décisions). |

## 8. Décisions à soumettre au client

Vingt décisions : les douze de la spécification, reformulées quand il le fallait, et huit nouvelles (D13 à D20). « Avant le lot 0 » : la décision change le schéma, les contrats ou la matrice posés une seule fois.

| # | Question | Recommandation | Quand |
|---|---|---|---|
| D1 | CA commercial : HT ou TTC ? Post-tension et ventes directes additionnées, alors que la règle actuelle les sépare ? Avoir compté à sa date ou sur le mois de sa facture ? | HT net d'avoirs, les deux activités additionnées avec le détail par activité toujours visible, avoir à sa propre date. Libellé « CA commercial HT », distinct du « CA facturé TTC » des écrans financiers, qui ne changent pas. | Avant le lot 0 |
| D2 | À quel commercial revient une facture : celui de l'affaire, celui du projet PROGIX, ou le titulaire du client ? | Dans l'ordre : commercial de l'affaire liée, sinon commercial du projet, sinon titulaire du client à la date de la facture, sinon « Non affecté ». Lier une affaire à un projet aligne le commercial du projet. | Avant le lot 0 |
| D3 | Quand une fiche devient-elle « client » ? L'ouverture de compte bloque-t-elle devis et livraisons ? | D'accord avec la proposition : fin de l'ouverture de compte, ou d'office dès la première facture ; alerte sans blocage. | Avant le lot 5 |
| D4 | Statuts d'affaire automatiques, et que faire quand la pièce recule (devis validé rejeté, commande annulée) ? | Automatiques vers l'avant comme proposé. En recul : l'affaire revient à « négociation », avec une activité tracée et un avis au commercial ; jamais « ratée » d'office. | Avant les lots 4 et 6 |
| D5 | Plafond de crédit : alerte ou blocage ? | Alerte seulement dans cette version. | Défaut acceptable |
| D6 | Fonction « agent commercial » de PROGIX et nouveau technico-commercial : deux fonctions ou une ? | Trancher maintenant. Recommandation : une seule fonction de vente, le technico-commercial ; les comptes « agent commercial » y passent et l'ancienne fonction est retirée des fonctions proposées. Deux fonctions aux noms voisins et aux droits différents seront une source d'erreurs d'attribution. | Avant le lot 0 |
| D7 | Les TC de BECOMAR vendent-ils pour AFRICA PT ? Objectifs par société ? | Comptes des TC limités à leur société sauf exception nommée ; objectif par commercial **et par société** (une colonne de plus, que l'on peut laisser à une seule société). | Avant le lot 0 |
| D8 | Le technicien d'étude est-il un ingénieur de PROGIX ? Qui crée le projet et le devis ? Le TC voit-il le devis et son montant ? | Oui, un ingénieur. L'ingénieur crée projet et devis sur « demande d'étude » du TC. Le TC voit le numéro, l'état, le montant et le PDF du devis signé de ses affaires, sans accès au menu Devis. | Avant le lot 0 |
| D9 | Historique du CA d'avant PROGIX ? Accroch' a-t-il servi en réel ? | Import unique du CA annuel par client, marqué « historique ». Les migrations d'Accroch' datent du 2026-12-10 : il n'a très probablement pas de données réelles, donc pas de lot 18, à confirmer d'un mot par le client. | Avant le lot 0 |
| D10 | Régions commerciales et régions de chantier | Distinctes, comme proposé. | Défaut acceptable |
| D11 | Délai « plus de 48 h » | 5 jours, réglable. Préciser en même temps le point de départ : date d'enregistrement. | Défaut acceptable |
| D12 | Maître d'ouvrage : nouveau type de partenaire ? | **Non** à un type exclusif. Le maître d'ouvrage se choisit parmi tous les partenaires, quel que soit leur type, comme le propriétaire d'un projet ; un type « Maître d'ouvrage » peut exister pour ceux qui ne sont que cela. | Avant le lot 1 |
| D13 | Plafond de crédit, assurance crédit, code client, conditions de paiement et commercial titulaire : propres à chaque société ou communs ? | Par société pour le plafond, l'assurance, le code client et les conditions (deux comptabilités, deux encours) ; commercial titulaire par société aussi. La fiche commune garde qualification, source, segment et chronologie. | Avant le lot 0 |
| D14 | Balance âgée : âge depuis la date de facture ou depuis l'échéance ? Faut-il retrouver la balance d'une date passée ? | Âge depuis la date de facture (tranches d'Accroch'), colonne « échu » en plus. Balance du jour, plus une photo hebdomadaire conservée pour comparer. | Avant le lot 0 (table des photos) |
| D15 | Impayé régularisé : marqué à la main ou constaté ? | Constaté : un retour impayé est régularisé quand un nouveau règlement a soldé les factures concernées. Un commentaire de suivi reste possible. La colonne « impayés » de la balance est un « dont », jamais ajoutée au total. | Avant le lot 0 |
| D16 | Affaire accrochée sans pièce PROGIX : compte-t-elle dans le carnet ? Quel critère pour « concrétisée » ? | Elle compte pour son CA estimé, marquée « estimé, à relier », pour que le carnet ne chute pas à la bascule. Concrétisée quand toutes les zones du devis validé ont leur bon, ou toutes les lignes de la commande de vente sont livrées. | Avant le lot 10 |
| D17 | Qui peut être responsable du traitement d'une réclamation, et pour quels services ? | Liste de services réglable, chaque service rattaché à une ou plusieurs fonctions de PROGIX (Production : responsable de production ; Facturation : comptabilité client et responsable administratif ; Bureau d'études : ingénieurs ; Logistique ; Qualité ; Commercial). Le responsable désigné accède à ses réclamations sans autre droit. | Avant le lot 0 |
| D18 | Ventes entre BECOMAR et AFRICA PT dans le CA, le carnet et la balance | Exclues partout des vues commerciales, visibles seulement dans les écrans du négoce. | Défaut acceptable, à confirmer |
| D19 | Bascule : date d'arrêt d'Accroch', période en lecture seule, redirection | Arrêt le jour de la mise en service du module, lecture seule un mois, puis retrait ; lot 19 à part, sur demande explicite pour la configuration de déploiement. | Avant la mise en production |
| D20 | Le directeur commercial crée-t-il les comptes de son équipe, comme dans Accroch' ? | Non : comptes et fonctions restent au directeur et au chef de projet ; le directeur commercial règle région, initiales et présence dans les statistiques. | Défaut acceptable |

Récapitulatif : **20 décisions**. Dix avant le lot 0 (D1, D2, D6, D7, D8, D9, D13, D14, D15, D17), une avant le lot 1 (D12), trois avant leur lot (D3, D4, D16), une avant la mise en production (D19), cinq dont la proposition par défaut peut être retenue sans attendre (D5, D10, D11, D18, D20).

## 9. Recommandations non bloquantes

1. Écrire un test par contrat financier sur un jeu fixe couvrant : facture d'acompte ancienne, avoir partiel, avoir total, chèque retourné, effet non échu, cession, vente directe sans projet.
2. Mesurer le calcul de la balance sur la base de recette avant de dessiner l'écran : l'imputation des règlements par dalle se rejoue pour toutes les factures ouvertes.
3. Garder la table `avis` très simple et la vider au-delà de quelques mois : les avis d'étapes existants ne sont pas stockés, la cloche mélangera deux natures de données.
4. Nommer sans ambiguïté le bloc d'accueil : `tableau-de-bord/commercial.tsx` existe déjà (tableau d'accueil « commercial » de PROGIX) ; « Tableau commercial » et « tableau de bord commercial » vont se confondre dans le menu et dans le code.
5. Prévoir dans le lot 17 les fonctions réglées à la main : le script de démonstration doit échouer clairement si une fonction d'origine n'a pas reçu ses droits commerciaux.
6. Faire relire par le conseiller, en plus du lot 0, les lots 2 et 3 (contrats financiers) avant de lancer les lots 9 et 10.
