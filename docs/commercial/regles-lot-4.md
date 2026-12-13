# Lot 4 : devis de projet vus par l'activité commerciale

Branche du lot, 2026-12-13. Règles et constats à fusionner par le coordinateur dans BUSINESS_RULES.md (section 15) et PROGRESS.md.

## Ce que le lot livre

- **`IPiecesAffaire`, source « projets »** (`Devis/Infrastructure/PiecesAffaireDevis.cs`) : pour des projets donnés, tous leurs devis, toutes versions, avec numéro, version, état, société, client du projet (lu à jour), montant net HT et TTC, dates d'envoi et de validation. Cible = le projet.
- **`IDevisLookup.ValidesParProjetsAsync`** (`DevisLookup.cs`) : commandé de chaque projet, en une requête pour plusieurs projets.
- **Appels de `ISuiviAffaires`** (`DevisEtatsEndpoints.cs`, par `SuiviAffairesDevis`) après l'enregistrement de l'envoi, de la validation, du rejet et de la nouvelle version.
- Règles pures et testées dans `Devis/Domain/ValidationDevis.cs`, classe `SuiviCommercialDevis`.

## Règles

1. **État lu** : un devis envoyé dont l'échéance est passée se lit « expire », même si l'expiration n'est pas encore écrite en base (elle l'est à la prochaine action sur les devis). La lecture n'écrit rien.
2. **Montant** d'un devis vu par l'affaire : `NetHT` (après remise) pour le HT, `TotalTTC` pour le TTC.
3. **Commandé d'un projet** : devis à l'état « valide » seulement (un devis remplacé ou rejeté n'en fait plus partie) ; net HT et TTC additionnés ; date de la première validation ; un projet sans devis validé est absent du résultat.
4. **Dalles commandées** (critère « concrétisée », D16) : les dalles ou zones qui figurent sur le document remis au client. Post-tension : une ligne sans surface ou sans prix n'y figure pas, elle n'est donc pas commandée (sinon l'affaire ne serait jamais concrétisée pour une dalle jamais livrée). Prix libre (autres activités) : toutes les zones, même à 0 DH (décision du 2026-12-12). Une dalle chiffrée par deux devis validés ne compte qu'une fois. **À confirmer par le métier.**
5. **Cessions** (D18) : les devis d'un projet dont le client est la fiche « société du groupe » ne sont pas renvoyés par `IPiecesAffaire`. `ValidesParProjetsAsync` ne filtre pas : il répond pour les projets demandés, et une affaire ne peut lier qu'un projet de son client (lot 6).
6. **Événements poussés** (source « projets », type « devis », cible = projet) :

   | Action sur le devis | Événement(s) |
   |---|---|
   | Marquer envoyé | `envoye` |
   | Valider | d'abord `remplace` pour chaque devis validé remplacé (variante sur projet lancé), puis `rejete` avec `RejetDOffice = vrai` pour chaque devis ouvert annulé d'office, enfin `valide` (un recul ne passe jamais après l'avancée) |
   | Rejeter (motif saisi) | `rejete`, `RejetDOffice = faux` |
   | Nouvelle version | `remplace` pour l'ancienne version (elle est remplacée par un brouillon : l'affaire recule tant que la suivante n'est pas validée, D4) |
   | Signature électronique interne, relecture, duplication | aucun (ni avancée ni recul) |
   | Expiration | aucun : pas d'événement prévu au contrat, ce n'est ni une avancée ni un recul selon D4 ; la lecture (règle 1) et le recalcul de nuit suffisent |

7. **Panne** : l'appel se fait après `SaveChanges`, avec un jeton neutre (l'abandon de la requête ne coupe pas l'avis) ; toute exception est journalisée en avertissement et n'interrompt ni l'action ni les avis suivants. Sans activité commerciale enregistrée, rien n'est appelé.

## Décision D8 : ce que le technico-commercial voit du devis

- Numéro, version, état et montant (HT et TTC) des devis des projets liés à ses affaires : portés par `PieceAffaire`, à afficher par le lot 6 (API) et le lot 12 (écran), dans le périmètre de l'affaire, sans le menu ni le droit Devis.
- `IPiecesAffaire` renvoie aussi les brouillons (le contrat dit « toutes versions ») : **proposition à faire trancher** : ne montrer au technico-commercial que les devis sortis du brouillon, un brouillon n'ayant ni relecture ni montant définitif.
- **PDF du devis signé** : `/api/devis/{id}/pdf` reste fermé au technico-commercial (règle de chemin `^/api/devis` de `ControleDroits.cs`, droit Devis). Deux voies pour le lot 6, à faire trancher :
  1. le devis **signé et cacheté par le client** (contexte de fichiers `devis_signe`, `IDevisDocuments.ContexteSigne`) se lit déjà par le contrat existant `IFichiersContenu` (`ListerAsync` puis `LireAsync`) : un point d'accès `/api/commercial/affaires/{id}/pieces/{devisId}/pdf` peut le servir après contrôle du périmètre de l'affaire et du lien, sans aucun fichier gelé ;
  2. le PDF **produit par PROGIX** (signature électronique et QR code) est mis en page par la Facturation (`DocumentsPdf.Devis`) : il faudrait un contrat de rendu comme `IRenduPdfVente` (`Contracts.cs`, gelé).

## Hors de la liste du lot (besoins signalés)

- **Suppression d'un brouillon** (`DevisEndpoints.cs`, non attribué au lot 4) : la version précédente, remplacée, retrouve son état (`EtatAvantRemplacement`), ce qui peut refaire d'une affaire une affaire accrochée. Il faudrait y appeler `ISuiviAffaires` avec `restaure` pour la version retrouvée (et `supprime` pour le brouillon). En attendant, le recalcul à l'ouverture de l'affaire et chaque nuit rattrape l'état.
- **Test de panne** : `BaseDeTest` ne permet pas de remplacer un service ; le test démarre une deuxième instance de l'API (même base) qui reste ouverte jusqu'à la fin de l'exécution, car Hangfire garde en statique le stockage et le journal de la dernière instance démarrée (l'arrêter faisait échouer les tests suivants qui mettent un courriel en file). Une option de `BaseDeTest` pour remplacer des services à la création de l'API serait plus propre.
