# Planning des demandes : conception et plan

Approuvé par Yassine le 2026-12-23 (« ok » sur la proposition, option A). Production (`main`) d'abord, report sur `refonte-interface` ensuite.

## But
Remplacer le fichier Excel de planning (projet, situation, client, commercial, date d'entrée, date d'envoi, société, ingénieurs, remarque, fichier) et ne plus laisser passer une date d'envoi. Une demande s'enregistre avec son seul libellé, bien avant de pouvoir remplir une fiche de projet, puis devient un projet sans ressaisie ni nouveau dépôt de fichiers.

Hors périmètre : reprise du fichier Excel (un exemple), planification par jour de travail, courriels.

## Approches
- **A, retenue** : une date limite d'envoi par demande. Simple, alertes claires ; ne montre pas la charge jour par jour.
- B : jours de travail et date limite. Montre la charge, mais demande une planification quotidienne.
- Projet « incomplet » au lieu d'une demande : écarté. Le code du projet porte la société, client et type y sont obligatoires, et toutes les listes le supposent.

## Règles
1. **Demande** : libellé obligatoire (200 car.). Facultatifs : description, ville, client (texte libre), commercial (liste des commerciaux), société, date d'entrée (aujourd'hui par défaut), remarque, fichiers.
2. **Affectation** : directeur et chef de projet seulement. Un ou plusieurs ingénieurs (fonctions `ingenieur` et `ingenieur_chef`, comptes actifs) et la date limite d'envoi. Modifiable tant que la demande n'est ni envoyée ni annulée. Chaque ingénieur ajouté reçoit un avis dans la cloche.
3. **États** : À affecter (aucun ingénieur), Affectée, En cours (« Commencer » : ingénieur affecté, chef de projet, directeur), Envoyée, Annulée (motif obligatoire, chef de projet et directeur). « Marquer envoyée » : mêmes personnes que « Commencer », depuis En cours ; annulable par le chef de projet et le directeur (retour à En cours). Une demande annulée peut être rétablie par eux.
4. **Visibilité** : directeur et chef de projet voient tout ; un ingénieur voit les demandes où il est affecté ; toute autre personne ayant le module voit celles qu'elle a créées ou dont elle est le commercial. Une demande non visible répond 404, fichiers compris (dépôt et liste).
5. **Transformer en projet** : à partir de En cours (ou Envoyée), une seule fois ; ingénieur affecté, chef de projet, directeur, avec le droit de créer un projet. La fiche « Nouveau projet » s'ouvre remplie (libellé, description, ville, société, commercial ; le nom du client en texte libre est montré et sert de recherche, il n'est jamais associé seul). Création du projet et lien dans la même transaction, avec verrou : deux clics ne créent pas deux projets.
6. **Fichiers** : à la transformation, ils sont déplacés (pas copiés) vers le contexte `projet`, donc dans l'onglet Documents. Ensuite la demande montre les documents du projet et ne reçoit plus de dépôt direct. Un déplacement interrompu est repris à la lecture suivante.
7. **Ingénieurs après transformation** : le projet n'a qu'un ingénieur d'exécution, qui n'est pas forcément celui du devis. Les ingénieurs de la demande ne sont donc PAS inscrits comme ingénieurs d'exécution : la fiche du projet les affiche avec un lien vers la demande, et le premier est proposé comme ingénieur du devis à la création du premier devis.
8. **Envoi** : la date limite reste suivie après la transformation. Marquer envoyé un devis du projet lié passe la demande à Envoyée automatiquement. Le retour d'un devis en brouillon ne la rouvre pas.
9. **Alertes** (demandes ni envoyées ni annulées, avec date limite, jour du Maroc par `HeureMaroc.Aujourdhui`) : la date n'a pas d'heure, donc **orange** si elle est aujourd'hui ou demain, **rouge** si elle est passée. Dans le planning (compteurs En retard, Dans les 24 h, À affecter ; couleur et texte, jamais la couleur seule) et dans la cloche pour les ingénieurs affectés, le chef de projet et le directeur. Une demande sans ingénieur avec une date proche alerte aussi le chef de projet et le directeur. L'avis change d'identifiant quand la demande passe de « 24 h » à « retard », pour notifier deux fois et pas chaque minute.
10. **Suppression** : aucune ; on annule avec un motif.

## Écrans
Menu **Planning** (`/planning`, groupe Suivi) : bascule Agenda / Liste (choix gardé par appareil), filtres ingénieur, état, société, recherche, bouton « Nouvelle demande ». Agenda : mois et semaine, demandes placées à leur date limite, précédent / suivant / aujourd'hui, demandes sans date dans un bandeau « Sans date ». Liste : colonnes du fichier Excel, triée par date limite. Téléphone : la liste en cartes ; l'agenda en liste de jours. Un clic ouvre la demande dans un panneau (détail, affectation, fichiers, actions) ; adresse `/planning?demande=<id>` utilisée par la cloche.

## Technique
- Module Projets, schéma `projets` : tables `demandes_planning` et `demandes_planning_ingenieurs` (UserId, UserNom, AffecteLe, AffectePar), nouvelle migration. `ProjetId` unique s'il est renseigné. Contrôle de concurrence sur les modifications.
- Domaine pur et testé : `Domain/DemandePlanning.cs` (états, transitions, `Alerte(DateOnly? limite, etat, DateOnly aujourdhui)` : `aucune`, `proche`, `retard`).
- API `Endpoints/PlanningEndpoints.cs` : `GET/POST /api/planning`, `GET/PUT /api/planning/{id}`, `PUT .../affectation`, `POST .../commencer | envoyer | annuler-envoi | annuler | retablir | projet`, `GET /api/notifications/planning`. La création du projet réutilise la validation et la numérotation de `ProjetsEndpoints`, extraites sans les dupliquer.
- Habilitations : module `planning` (écriture : commercial, ingénieurs, agent commercial ; accordable), règle de chemin `/api/planning`.
- Fichiers : contexte `demande_planning` ; nouvelle méthode de contrat `DeplacerAsync(contexte, cibleId, nouveauContexte, nouvelleCibleId)`.
- Devis vers Projets : nouvelle interface dans `Contracts.cs`, appelée après l'envoi d'un devis.
- Temps réel : abonnement existant (`useActualisation`) sur le type de l'entité.

## Étapes, chacune avec ses tests d'abord et son commit
1. Domaine et migration. Tests unitaires : transitions permises et refusées ; alerte pour hier, aujourd'hui, demain, après-demain, sans date, envoyée, annulée.
2. API, visibilité, affectation, fichiers. Tests d'intégration : libellé seul accepté ; ingénieur qui tente d'affecter 403 ; demande d'autrui 404 ; annulation sans motif refusée.
3. Transformation. Tests : projet créé avec les champs repris, fichiers déplacés dans Documents, deux appels simultanés donnent un seul projet, champs obligatoires manquants refusés sans rien créer, refus depuis Affectée.
4. Avis et envoi automatique par le devis. Tests : destinataires, identifiant distinct 24 h / retard, silence après envoi, devis envoyé passe la demande à Envoyée.
5. Écrans, essai dans un navigateur (ordinateur et téléphone), documentation (BUSINESS_RULES, DECISIONS, PROGRESS, PROJECT).

## Points à surveiller
- Libellé fait d'espaces ; date limite antérieure à la date d'entrée (avertir, sans refuser : le fichier réel en contient).
- Ingénieur désactivé après affectation : reste affiché, n'est plus proposé.
- Projet lié supprimé ensuite : la demande le dit et reste lisible.
- Fichier en cours d'envoi au moment de la transformation : il finit dans Documents.
- Commercial ou société vides : aucun filtre ni écran ne doit échouer.
