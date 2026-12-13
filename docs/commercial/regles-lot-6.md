# Lot 6 : Affaires, API (règles et constats)

Activité commerciale, palier 3, développé le 2026-12-13 par Expert Quartz. Points d'accès `/api/commercial/affaires` ; logique : `Domain/Pipeline.cs` (règles pures), `Application/PiecesAffaires.cs` (lecture des pièces et recalcul), `Infrastructure/SuiviAffaires.cs` (avis des modules), `Application/RecalculAffaires.cs` (tâche de nuit). À fusionner par le coordinateur dans BUSINESS_RULES 15 et PROGRESS.md.

## Points d'accès

| Route | Rôle | Condition |
|---|---|---|
| `GET /` | Liste et colonnes du pipeline (nombre et CA estimé par statut, CA en cours), filtres `q`, `commercialId`, `source`, `statut`, `entite`, `ficheId`, `partenaireId` (ajoutés par la passe des paliers 3 et 4 ; `partenaireId` aussi dans chaque ligne) | périmètre |
| `GET /options` | Commerciaux (sauf pour un technico-commercial), techniciens d'étude (ingénieurs actifs), statuts, unités | groupe |
| `GET /{id}` | Fiche de l'affaire, **recalculée à l'ouverture** ; prescripteurs, concurrent, projet lié, liens et pièces, chronologie, livraisons prévues, droits | périmètre |
| `POST /` ; `PUT /{id}` | Création, modification | `com_affaires` M (technico-commercial : ses affaires) |
| `POST /{id}/statut` ; `POST /{id}/perte` | Statut à la main ; clôture ratée | idem |
| `GET`, `POST /{id}/activites` | Comptes rendus (aussi dans la chronologie de la fiche) et prochaine action | idem, ou technicien d'étude (sans prochaine action) |
| `PUT /{id}/prochaine-action` | Fixer ou effacer (action faite) | `com_affaires` M |
| `PUT /{id}/etude` | Étude et offre, technicien d'étude | idem, ou technicien d'étude (sans changer le technicien) |
| `POST /{id}/demande-etude` ; `GET /{id}/demande-etude` | Demande d'étude (D8) ; données pour préremplir le projet | M ; lecture aussi pour `etudes_affectation` une fois l'étude demandée |
| `GET /{id}/candidats` | Projets, devis de vente (ajoutés par la passe des paliers 3 et 4) et commandes de vente du client et de la société de l'affaire, pas encore liés (recherche limitée côté serveur) | M |
| `POST /{id}/liens` ; `DELETE /{id}/liens/{lienId}` | Lier, retirer un lien | M ; lien d'un projet aussi par `etudes_affectation` une fois l'étude demandée, avec avis au commercial (passe des paliers 3 et 4) |
| `GET /{id}/pieces` | Lecture des pièces liées | périmètre |
| `GET /{id}/pieces/{devisId}/pdf` | Devis signé et cacheté (D8) | périmètre |
| `GET`, `PUT /{id}/livraisons-prevues` | Livraisons prévues HT par mois | `com_carnet` (technico-commercial : ses affaires ; logistique : toutes) |

Groupe : `com_affaires`, `com_carnet`, qualité ingénieur ou `etudes_affectation` ; le périmètre (`Perimetre.Affaires`) fait le reste (technico-commercial : commercial ou technicien de l'affaire ; sans `com_affaires` : technicien de l'affaire ; compte limité : sa société, 404 sur l'autre par `IEntitesPieces`).

## Règles codées

**Pipeline et dates** (règles d'Accroch', `Pipeline.Appliquer`) : « en étude » fixe le début d'étude et « devis remis » la date d'offre s'ils sont vides ; « accrochée » ou « concrétisée » fixe accroche et clôture, efface la prochaine action et la perte ; un autre statut efface accroche et clôture. Chaque changement trace une activité « changement de statut » (auteur « PROGIX » pour un changement automatique).

- **Interprétation** : la perte effacée à l'accroche comprend motif, précision, produit perdu, justificatif et concurrent (Accroch' n'effaçait que motif et concurrent). Les observations du TC restent.
- **Concrétisée ne se choisit pas à la main** (D16, le passage manuel d'Accroch' disparaît) ; **ratée** passe par `/perte`. Une affaire ratée se rouvre à la main (statut du pipeline), sa perte reste écrite comme dans Accroch'.

**Perte** : motif obligatoire, pris dans la liste réglable `motif_perte` ; concurrent choisi ou créé à la volée par son nom (comparaison sans casse) ; date de clôture du jour, plus d'accroche ni de prochaine action ; trace « Affaire ratée, retenue par X. ».

**Statuts automatiques** (D4, D16, `Pipeline.Decider`), d'après la lecture des pièces liées (réserve L10) :

- Seules comptent les pièces du **client** (partenaire de la fiche) et de la **société** de l'affaire, d'un projet non supprimé. Un projet dont le client a changé, un projet supprimé, une vente supprimée ne comptent plus (recul si c'était la seule pièce validée).
- Devis remis : un devis de projet sorti du brouillon avec une date d'envoi, ou un devis de vente signé. Accrochée : un devis de projet validé (`IDevisLookup.ValidesParProjetsAsync`) ou une commande de vente non annulée. Concrétisée : **chaque** commande retenue entièrement livrée (projet : toutes les dalles commandées du devis validé portées par un bon, `ICarnetProjets.DallesLivrees` ; vente : `CommandeVenteResume.EntierementLivree`).
- Vers l'avant seulement pour un statut plus bas que ce que prouvent les pièces ; date de l'offre = premier envoi, date d'accroche = première validation ou création de commande.
- **Recul** : affaire accrochée ou concrétisée sans plus aucun devis validé ni commande en cours : retour à « négociation », activité tracée et **avis au commercial** (genre « alerte », lien `/commercial/affaires/{id}`, société respectée). Jamais « ratée » d'office.
- **Correction sans avis** : concrétisée qui n'est plus entièrement livrée (bon de vente annulé) : retour à « accrochée ».
- **Interprétations à valider** : une affaire **sans lien** garde ses statuts manuels (« accrochée, estimé, à relier », D16) ; une affaire **ratée** n'est jamais modifiée d'office (ni avance ni recul) ; un statut ouvert (contact à négociation) ne recule jamais d'office.
- **Cohérence avec les pièces** (`Pipeline.RefusManuel`, `RefusPerte`), interprétation : quand des pièces sont liées, on ne met pas « accrochée » à la main sans devis validé ni commande, on ne revient pas en arrière tant qu'un devis lié est validé ou une commande en cours, et on ne clôt pas « ratée » dans ce cas (rejeter le devis ou annuler la commande d'abord). Sans cela, le recalcul de nuit défaisait la saisie.

**Avis des modules** (`SuiviAffaires`) : l'avis désigne les affaires liées (source projets : le projet cible ; source négoce : le devis, la commande ou le devis d'origine) ; elles sont recalculées par la lecture, comme à l'ouverture. Un devis rejeté d'office ne produit rien. La chronologie cite la pièce (« DEV-00012-2026 v2 rejeté »). Une panne est journalisée, jamais remontée à l'appelant. Les dépendances se lisent à l'appel (`IServiceProvider`) : Devis et Négoce appellent ce service et sont aussi lus par lui.

**Liens** : projet, devis de vente ou commande de vente. Refus : prospect non rattaché (rattacher la fiche d'abord, `POST /fiches/{id}/rattacher`), pièce d'un autre client, pièce d'une autre société (« une affaire ne lie que les pièces de sa société »), pièce déjà liée (à cette affaire ou à une autre, nommée), commande issue d'un devis déjà lié ailleurs (ou devis dont la commande est liée ailleurs : pas de double compte). Une commande issue d'un devis lié est lue d'office avec lui. Le lien trace une activité, aligne le commercial du projet (D2, `DefinirCommercialAsync` ; un refus est tracé sans bloquer le lien) et recalcule l'affaire. Retirer un lien recalcule aussi.

**Commercial** (D2) : à la création, celui choisi par la direction, sinon le titulaire du client chez la société, sinon la personne elle-même si elle a la qualité commercial ; un technico-commercial est toujours le commercial de ses affaires et ne crée pas d'affaire sur un client tenu par un autre chez la société (Accroch'). Changement réservé à qui n'est pas limité à son portefeuille ; les projets liés suivent. Société : celle choisie, sinon celle du compte, sinon BECOMAR ; elle ne change plus ensuite (sauf réaffectation du projet lié, lot 0).

**Projet lié** : la fiche de l'affaire renvoie `projetLie` (ville, surface des dalles, intervenants avec leurs noms) ; l'affaire garde sa copie d'avant le lien (réserve L12).

**Technicien d'étude** (D8) : un ingénieur actif, désigné par qui modifie l'affaire. Sans droit sur les affaires, il voit les siennes et y écrit l'étude et l'offre et les comptes rendus, sans prochaine action, sans statut, sans changer de technicien.

**Pièces vues par le technico-commercial** (D8) : numéro, version, état, montants HT et TTC, dates, et `devisSigne` (un devis validé avec un dépôt `devis_signe`). **Brouillons masqués à qui n'a pas le droit Devis** (le technico-commercial ne les voit jamais ; la direction commerciale, qui a les devis en consultation, les voit).

**Devis signé et cacheté** (D8) : `GET /{id}/pieces/{devisId}/pdf` sert le dernier dépôt du contexte `devis_signe` par `IFichiersContenu` (`ListerAsync` puis `LireAsync`), type de contenu d'après l'extension (PDF ou image numérisée). Contrôles : affaire dans le périmètre (sinon 404), devis d'un projet lié actif à l'affaire et pas un brouillon pour qui ne les voit pas (sinon 404 « Ce devis n'appartient à aucun projet lié à l'affaire. »), dépôt existant (sinon 404 « Aucun devis signé et cacheté par le client n'a été déposé pour ce devis. »). `/api/devis/{id}/pdf` reste fermé au technico-commercial (vérifié par test).

**Demande d'étude** (D8) : `EtudeDemandeeLe`, trace dans la chronologie (« demandée de nouveau » à la relance), avis aux détenteurs de `etudes_affectation` (genre « à valider ») avec le lien `/projets?nouveau=1&affaire={id}` pour le lot 12 ; refusée sur une affaire ratée ; le statut ne change pas. `GET /{id}/demande-etude` donne de quoi préremplir le projet (client, société, libellé, ville, adresse, surface, commercial, prescripteurs), ouvert aux détenteurs de `etudes_affectation` une fois l'étude demandée.

**Comptes rendus** : types appel, visite de chantier, rendez-vous, courriel, devis, relance, note ; 4000 caractères ; date passée ou présente ; écrits aussi avec la fiche (`FicheId`) pour paraître dans sa chronologie. Prochaine action facultative (300 caractères), remplace la précédente.

**Livraisons prévues** : par mois, en HT, pour une affaire accrochée ou concrétisée (règle d'Accroch') ; montant vide ou nul : la prévision est retirée ; négatif refusé ; mois 1 à 12. Droit carnet en modification : technico-commercial sur ses affaires, direction et logistique sur toutes. Le carnet à plusieurs affaires (`/api/commercial/carnet/previsions`) reste au lot 10.

**Coordonnées du décideur** : masquées sans `com_coordonnees` (`{ valeur, masquee }`) ; une valeur existante cachée n'est ni contrôlée ni remplacée à l'enregistrement.

**Tâche de nuit** (`commercial-recalcul-affaires`, 2 h) : recalcul des affaires non ratées qui ont au moins un lien, par paquets de 200 (rattrape les avis manqués, un avis perdu (le bon de projet envoie `livre` depuis la deuxième passe), un projet supprimé ou restauré, un bon de vente annulé) ; **passage client à la première facture** des fiches prospects rattachées que personne n'ouvre (`Rattachement.VerifierFacturesAsync`, D3, besoin du lot 5) ; purge des avis. Chaque partie est indépendante.

## Constats et points pour le coordinateur

- Un **bon de livraison de projet** envoie l'avis `livre` (ajouté par la deuxième passe sur les fichiers gelés, 2026-12-13) : l'affaire liée se concrétise dès le bon de la dernière dalle. Si l'avis se perd, l'ouverture de l'affaire ou le recalcul de nuit rattrape.
- Le succès du service du devis signé n'est testé qu'en test unitaire (stockage S3 absent des tests d'intégration) ; les refus le sont en intégration.
- `PiecesAffaires` et `Rattachement` sont construits à la demande (module gelé) : un enregistrement `AddScoped` serait plus propre au prochain passage sur `CommercialModule.cs`.
- La liste des affaires est plafonnée à 1000 lignes (les plus récemment modifiées), sans pagination : suffisant pour l'écran en colonnes, à revoir si le volume grandit.
- Aucun fichier gelé touché, aucune migration.
