# Besoins relevés dans les fichiers gelés (à traiter par Expert Bastion entre deux paliers)

| Origine | Besoin | Décision du coordinateur |
|---|---|---|
| Lot 8 | `IUtilisateursLookup.ParFonctionsAsync(codes)` pour lister les personnes d'une fonction (contournement actuel par `AvecDroitAsync`). | À ajouter. |
| Lot 16 | Contrat de lecture des activités et des catégories d'articles pour valider `Produit.Activite` et proposer `CategorieArticleId`. | À ajouter. |
| Lot 4 | La suppression d'un brouillon de devis (`DevisEndpoints.cs`) doit appeler `ISuiviAffaires` (`supprime`, et `restaure` pour la version précédente). | À ajouter (le recalcul nocturne rattrape en attendant). |
| Lot 4 | D8 : PDF du devis pour le technico-commercial. | Servir le devis signé et cacheté (`devis_signe`) par `IFichiersContenu` sous `/api/commercial/affaires/{id}/...` (lot 6). Brouillons masqués au technico-commercial. |
| Lot 4 | `BaseDeTest` : option pour remplacer un service dans les tests d'intégration. | Souhaitable. |
| Lot 14 | Sélecteur d'affaire du client dans la saisie d'une réclamation. | Lot 12, une fois le lot 6 fait. |
