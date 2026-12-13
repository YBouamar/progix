# Besoins relevés dans les fichiers gelés (à traiter par Expert Bastion entre deux paliers)

| Origine | Besoin | Décision du coordinateur | Fait (2026-12-13, passe entre les paliers 1 et 2) |
|---|---|---|---|
| Lot 8 | `IUtilisateursLookup.ParFonctionsAsync(codes)` pour lister les personnes d'une fonction (contournement actuel par `AvecDroitAsync`). | À ajouter. | Ajouté ; le lot 8 l'utilise (`ReclamationsEndpoints.cs`). |
| Lot 16 | Contrat de lecture des activités et des catégories d'articles pour valider `Produit.Activite` et proposer `CategorieArticleId`. | À ajouter. | `IProjetsLookup.ActivitesAsync` et `ICategoriesArticlesLookup` (Négoce) ; validation dans `ParametresEndpoints.cs`, choix proposés à l'écran. |
| Lot 4 | La suppression d'un brouillon de devis (`DevisEndpoints.cs`) doit appeler `ISuiviAffaires` (`supprime`, et `restaure` pour la version précédente). | À ajouter (le recalcul nocturne rattrape en attendant). | `DevisEndpoints.cs` signale `supprime` puis `restaure` (`SuiviCommercialDevis.Suppression`). |
| Lot 4 | D8 : PDF du devis pour le technico-commercial. | Servir le devis signé et cacheté (`devis_signe`) par `IFichiersContenu` sous `/api/commercial/affaires/{id}/...` (lot 6). Brouillons masqués au technico-commercial. | Écrit dans la spécification (3.4, lot 6). |
| Lot 4 | `BaseDeTest` : option pour remplacer un service dans les tests d'intégration. | Souhaitable. | `BaseDeTest.Substituer<T>` ; le test de panne du lot 4 n'ouvre plus de deuxième API. |
| Lot 14 | Sélecteur d'affaire du client dans la saisie d'une réclamation. | Lot 12, une fois le lot 6 fait. | Ajouté à la liste du lot 12. |
| Lot 5 | Enregistrer `Rattachement` dans `CommercialModule.cs` (`AddScoped`). | À ajouter. |
| Lot 5 | Harmoniser `Fiches.PourPartenaireAsync` (lot 0) avec `Rattachement.FichePourPartenaireAsync` (fiche cliente seulement pour un type client ou un partenaire déjà facturé, D3). | À harmoniser sur la règle du lot 5. |
| Lot 5 | Index unique sur `fiches.CleDoublon` (créations simultanées). | À ajouter (migration du schéma commercial). |
| Lot 5 | Doublon par téléphone : ne pas nommer le partenaire à un technico-commercial (cohérent avec le masquage des coordonnées). | À appliquer. |
| Lot 5 | Passage client à la première facture : l'appeler aussi depuis la tâche de nuit (lot 6). | Lot 6. |
| Lot 11 | Rattachement d'une fiche à un partenaire : `PartenaireCombo` lit `/partenaires` (droit Clients exigé). Utiliser l'option `clients` (`/api/clients/recherche`) ou une recherche de partenaires tous types en lecture seule pour les commerciaux. | À traiter (lot 1 ou passe Bastion). |
| Lot 11 | Libellés des types de partenaire absents des réponses (écrits en dur dans 3 écrans). | Ajouter `typeLabel` aux réponses. |
| Lot 7 | `PartenaireLegal` : champs dédiés (RC, IF) au lieu de la chaîne `Identifiants`. | À ajouter. |
| Lot 7 | Noms et dates des validateurs dans `OuvertureCompte` et `DemandePlafond` (migration commerciale). | À ajouter. |
| Lot 13 | `GET /commercial/validations` : ajouter `modaliteDemandee` des plafonds. | Petit ajout (lot 7). |
| Lot 13 | Cloche : bouton « Tout marquer comme lu » (`/notifications/commercial/tout-lu` existe). | Souhaitable. |
| Lot 6 | Enregistrer `PiecesAffaires` en `AddScoped` dans `CommercialModule.cs`. | À ajouter. |
| Lot 6 | Création d'un bon de livraison de projet (Facturation) : appeler `ISuiviAffaires` avec `livre`. | À ajouter. |
