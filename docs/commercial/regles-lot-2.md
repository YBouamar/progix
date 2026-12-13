# Lot 2 : lectures de la facturation pour l'activité commerciale

Branche du lot, 2026-12-13. Module Facturation : `IChiffreAffairesClients`, `ICreancesClients`, `ICarnetProjets` (source `projets`). Règles appliquées et interprétations à valider par le coordinateur avant la fusion dans BUSINESS_RULES 15.

## Fichiers

- Créés : `backend/src/Modules/Progix.Modules.Facturation/Infrastructure/ChiffreAffairesFacturation.cs`, `CreancesFacturation.cs`, `CarnetProjetsFacturation.cs` ; `backend/tests/Progix.Tests/Facturation/CommercialFacturationTests.cs` (13 tests) ; `backend/tests/Progix.IntegrationTests/CommercialFacturationTests.cs` (3 tests).
- Modifié : `backend/src/Modules/Progix.Modules.Facturation/FacturationModule.cs` (enregistrement des trois contrats).
- Aucune migration, aucun point d'accès : les trois contrats ne sont lus que par le module Commercial (lots 9a et 10).

## Cessions (décision D18)

- Les fiches « société du groupe » se lisent par `IPartenairesLookup.FicheGroupeAsync` pour chaque société (aujourd'hui seule la fiche d'AFRICA PT existe). Tout ce qui porte l'une d'elles comme client est exclu : factures et avoirs (client figé sur la facture), pièces ouvertes, retours impayés, règlements, et les projets entiers dans le carnet (aucune ligne renvoyée pour eux).
- En post-tension, la cession de BECOMAR à AFRICA PT passe par le négoce (lot 3) : elle n'apparaît dans la facturation que si un projet a pour client la fiche du groupe, cas couvert par le test.

## CA commercial HT (`IChiffreAffairesClients`, décision D1)

- Une ligne par facture datée de la période, au **net HT** (`NetHT`, acompte déjà facturé déduit) et au TTC ; une ligne par avoir non annulé daté de la période, montants négatifs, au client et au projet de sa facture.
- **Interprétation** de « facture non annulée » : une facture de la facturation ne s'annule que par un avoir total. Elle reste donc comptée à sa date, et l'avoir total la compense à **sa propre date** (avoir à sa date, D1). Exclure la facture annulée et son avoir total aurait changé le CA d'un mois passé à l'émission de l'avoir. Sur l'année, facture et avoir total s'annulent.
- Ancienne facture d'acompte : comptée pour son montant ; la facture de livraison qui suit compte pour son net : l'acompte ne compte qu'une fois.
- Activité : celle du projet (`ProjetResume.Activite`), `post_tension` si le projet est introuvable. `CommandeVenteId` toujours nul.
- Écart attendu avec les écrans financiers (BUSINESS_RULES 10) : TTC, avoir rattaché à sa facture ; voulu par D1.

## Créances (`ICreancesClients`, décisions D14 et D15)

- **Pièces ouvertes** : factures non annulées dont le reste (`Imputation.Imputer`, toutes les factures du projet imputées ensemble) est strictement positif ; reste = facturé moins avoirs moins réglé imputé, effets non échus compris dans le dû ; « dont effets en portefeuille » = effets non échus imputés à la facture. C'est exactement le reste de `IEncoursProjet` et de la liste des factures (vérifié par test d'intégration). Un trop-perçu n'apparaît pas.
- **Bons non facturés** : un bon sans facture, valorisé comme la facture qui le reprendra (prix net du devis validé le plus récent contenant la dalle, quantité du devis pour une ligne hors m², sinon surface livrée), **acompte déjà facturé déduit** (il figure déjà dans les créances par l'ancienne facture d'acompte), TVA 20 % arrondie sur le total ou 0 pour un client exonéré. Date = date du bon, sans échéance. Une dalle hors de tout devis validé vaut 0 ; un bon à 0 n'est pas listé.
- **Retours impayés** : chèques et effets marqués « retourné impayé ». Motif rendu sans le préfixe « Chèque retourné impayé le jj/mm/aaaa : ». **Régularisation constatée**, dalle par dalle de la ventilation du règlement retourné :
  - dalle facturée (au moins une facture non annulée la porte) : régularisée quand toutes ses factures non annulées sont soldées (reste nul ou négatif) ; un effet non échu ne solde pas ;
  - dalle pas encore facturée (paiement d'avance) : régularisée quand des règlements encaissés (non annulés, hors remboursements, effets échus) datés du jour du retour ou après couvrent la part retournée sur cette dalle ;
  - ancien règlement non ventilé : suit sa facture (soldée ou annulée).
  Le retour est régularisé quand toutes ses dalles le sont. À confirmer par le métier : un effet de remplacement non échu laisse le retour « non régularisé ».
- **Règlements** : encaissements non annulés, hors remboursements, datés de la période ; les effets reçus non échus **sont compris** (le contrat ne les exclut pas, le mode est rendu : le lot 10 peut les écarter du « recouvré 7 jours » s'il le veut). Un chèque retourné est annulé, donc absent.

## Carnet (`ICarnetProjets`)

- Une ligne par projet demandé et connu (zéros si rien n'est livré), sauf projet d'un client du groupe.
- Livré HT : tous les bons de livraison et d'intervention (un bon émis ne s'annule pas dans PROGIX : « non annulé » ne filtre rien), au prix net du devis validé, **sans** déduire l'acompte (il ne livre rien).
- Facturé HT : net HT de toutes les factures du projet moins avoirs non annulés (une facture annulée par avoir total s'efface ainsi).
- Non facturé TTC : même valeur que la pièce « bon non facturé » des créances.
- Dalles livrées : dalles ou zones portées par un bon (critère « concrétisée », D16).
- Coût : un appel à `IDevisLookup.ValidesAsync` par projet qui a des bons (prix par dalle ; `ValidesParProjetsAsync` du lot 4 ne donne que les totaux).

## Constats

- `Paiements.Jour` (imputation) prend la date UTC du jour ; les contrats font de même pour que leurs restes égalent ceux de la facturation.
- Aucun besoin dans un fichier gelé.
