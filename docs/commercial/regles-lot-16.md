# Lot 16 : Paramètres commerciaux

Écran `web/src/app/(app)/commercial/parametres/` (sous `/commercial`, pas dans Paramétrage : le directeur commercial y accède sans le droit `parametrage`, réserve C11). API : `/api/commercial/parametres` (`Endpoints/ParametresEndpoints.cs`).

## Droits

- Lecture et écriture : fonctionnalité `com_parametres` (consultation pour voir, modification pour régler). D'origine : directeur commercial et chef de projet en modification, directeur en accès complet. Aucun autre droit n'est exigé, en particulier pas `parametrage` ni `utilisateurs`.
- Exception : `GET /api/commercial/parametres/referentiels` est ouvert à toute personne connectée (les listes de paramètres se lisent quel que soit le niveau, règle générale de BUSINESS_RULES.md). Il renvoie les listes (valeurs inactives comprises, pour afficher l'existant), les régions, l'équipe (identifiant, nom, région, initiales, présence dans les statistiques), les services (code, libellé, actif), les concurrents et les délais. Les autres lots l'utilisent pour leurs formulaires.

## Règles

- **Régions commerciales (D10)** : nom unique (sans tenir compte de la casse), 100 caractères au plus. Ordre réglable. Une région utilisée (équipe, conditions des clients, CA prévu) se désactive, elle ne se supprime pas.
- **Équipe (D20)** : le directeur commercial règle la région, les initiales (3 lettres au plus, mises en majuscules) et la présence dans les statistiques. Les comptes et les fonctions restent au directeur et au chef de projet : seule une personne ayant la qualité « commercial » (technico-commercial, directeur commercial, manager commercial) peut rejoindre l'équipe. Retirer un membre de l'équipe ne touche ni son compte, ni ses affaires, ni son portefeuille.
- **Listes** (sources, segments, produits d'intérêt, motifs de perte, natures de service) : le code est calculé à la création depuis le libellé (sans accents ni ponctuation, unique dans la liste) et ne change plus ; renommer ne change que le libellé. Libellé unique dans une liste (sans tenir compte de la casse). Une valeur utilisée par une fiche, une affaire ou une réclamation se désactive, elle ne se supprime pas. Une liste garde au moins une valeur active (désactivation ou suppression de la dernière refusée). Produit d'intérêt : activité de PROGIX facultative (texte libre de 60 caractères au plus, non vérifié faute de contrat de lecture des activités) ; la catégorie d'articles du négoce est acceptée par l'API mais pas encore proposée à l'écran.
- **Services des réclamations (D17)** : libellé unique, code calculé comme pour les listes. Chaque service est rattaché à au moins une fonction existante (le responsable désigné se choisit parmi ses membres). Un service qui porte des réclamations se désactive, il ne se supprime pas. Les fonctions déjà rattachées à un service restent acceptées même si la fonction a disparu depuis.
- **Concurrents** : nom unique (sans tenir compte de la casse). Un concurrent porté par une affaire ne se supprime pas. Les concurrents se créent aussi à la volée à la clôture d'une affaire ratée (lot 6).
- **Délais (D11)** : six entiers positifs, bornés (heures 1 à 8760, jours 1 à 365, mois 1 à 120) : 24 h (24), 48 h (48), plus de 48 h (120, soit 5 jours), vérification (7 jours), alerte des actions (7 jours), conservation des avis (6 mois). Ils s'écrivent dans la table `parametres` (clés de `ClesParametre`). Une échéance déjà calculée ne change pas : le nouveau délai vaut pour les réclamations enregistrées ensuite, renvoyées en traitement ou réaffectées. Aucune contrainte d'ordre entre les trois délais en heures n'est imposée (non décidée par le métier).

## Points d'accès

| Route | Droit | Rôle |
|---|---|---|
| `GET /api/commercial/parametres` | `com_parametres` | Vue d'ensemble de l'écran (régions, équipe et personnes disponibles, listes avec usages, services, concurrents, délais, fonctions) |
| `GET /api/commercial/parametres/referentiels` | connecté | Lecture des référentiels pour les formulaires |
| `POST /regions`, `PUT /regions/{id}`, `PUT /regions/ordre`, `DELETE /regions/{id}` | `com_parametres` en modification | Régions |
| `PUT /equipe/{userId}`, `DELETE /equipe/{userId}` | idem | Équipe (le PUT crée le membre au besoin) |
| `POST /listes/{type}`, `PUT /listes/{type}/{id}`, `PUT /listes/{type}/ordre`, `DELETE /listes/{type}/{id}` | idem | Listes (`type` : source, segment, produit, motif_perte, nature_service) |
| `POST /services`, `PUT /services/{id}`, `PUT /services/ordre`, `DELETE /services/{id}` | idem | Services des réclamations |
| `POST /concurrents`, `PUT /concurrents/{id}`, `DELETE /concurrents/{id}` | idem | Concurrents |
| `PUT /delais` | idem | Délais |

Erreurs : saisie invalide en 400 (`ValidationProblem`), refus métier (doublon, valeur utilisée, dernière valeur active) en 409 avec `{ message }` en français.

## Tests

`backend/tests/Progix.IntegrationTests/CommercialParametresTests.cs` : directeur commercial sans le droit `parametrage` ; refus d'écriture et de lecture complète pour un technico-commercial (lecture des référentiels permise) ; régions (doublon, ordre, suppression d'une région utilisée) ; équipe (qualité commerciale exigée, initiales, région) ; listes (code stable, valeur utilisée, dernière valeur active, activité d'un produit) ; services (fonctions existantes, service utilisé) ; concurrents ; délais (bornes, relecture dans `parametres`) ; calcul du code d'une valeur.
