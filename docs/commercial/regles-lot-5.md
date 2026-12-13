# Lot 5 : Prospects et fiches, API (règles et constats)

Activité commerciale, palier 2. Points d'accès : `/api/commercial/prospects` (liste, `options`, création, `import`, `import/trame.xlsx`, `export.xlsx`), `/api/commercial/fiches/{id}` (fiche, modification, `conditions/{entite}`, `statut-prospect`, `rattacher`, `affecter`, `activites`, `coordonnees`, `archive`), `/api/commercial/fiches/partenaire/{partenaireId}`, `/api/commercial/clients`, `/api/commercial/prescripteurs` (et `concurrents`). Logique : `Application/Rattachement.cs`, `Application/ImportProspects.cs`, `Application/Portefeuille.cs`.

## Règles codées

**Droits** (chaque point d'accès pose sa condition) :

- Lecture des fiches : `com_tiers` ou `com_prospects` en consultation, dans le périmètre (`Perimetre.Fiches` : le technico-commercial ne voit que les fiches dont il est titulaire chez une société).
- Écrire sur une fiche (modification, comptes rendus, qualification, rattachement, compléter une coordonnée) : `com_tiers` en modification, ou `com_prospects` en modification pour un prospect.
- Créer un prospect : `com_prospects` en modification. Importer : `com_import_prospects`. Exporter : `com_export_prospects`. Archiver ou restaurer un prospect : `com_prospects` au niveau suppression.
- Affecter le titulaire : `com_portefeuille`. Conditions par société : `com_tiers` en modification ; le technico-commercial seulement chez la société dont il est titulaire ; région et assurance crédit réservées à `com_portefeuille` (refus si la valeur change sans ce droit). Plafond et code client ne se saisissent pas ici (circuits du lot 7).
- Portefeuille clients (`/clients`) : `com_tiers`. Prescripteurs : lecture avec `com_tiers`, `com_affaires` ou `com_prospects` ; création avec `com_tiers` ou `com_affaires` en modification.

**Création d'un prospect, sans doublon** (BUSINESS_RULES 15, réserve L4) :

- Même nom normalisé (`Fiches.Cle` : sans accents, casse ni ponctuation) qu'une fiche existante, archivée ou non, prospect ou client : refus 409, la fiche existante et ses titulaires sont nommés (sans l'ouvrir à qui ne la voit pas).
- Parmi les partenaires, par `IPartenairesEcriture.DoublonsAsync` : ICE, CIN ou même nom : refus 409 non confirmable, le partenaire est proposé (`partenaires.bloquants` et `partenaires.probables`), l'écran ouvre sa fiche par `POST /fiches/partenaire/{id}`. Même téléphone seulement : 409 `confirmable: true`, création avec `malgreDoublonsProbables`.
- Titulaire : celui choisi par qui a `com_portefeuille` (facultatif) ; sinon la personne elle-même si elle est de qualité commercial (le technico-commercial garde ce qu'il saisit) ; sinon personne (« à affecter », cas du secrétariat). Société : celle choisie, sinon celle du compte, sinon BECOMAR ; un compte limité ne choisit pas l'autre société ; le commercial ne doit pas être limité à l'autre société.
- Nature calculée : morale avec ICE ou RC, physique avec CIN, sinon autre. Une personne physique (CIN sans ICE ni RC) s'écrit « prénom nom » : refus de saisie sinon (le rattachement l'exigerait, lot 1).
- Longueurs alignées sur la fiche partenaire (téléphone 30, RC 40, IF et patente 30, CIN 20) pour que le rattachement ne soit pas refusé ensuite ; ICE de 15 chiffres ; source, segment et produits pris dans les listes réglables.
- Trace « Prospect créé. » dans la chronologie.

**Fiche d'un partenaire existant** (`POST /fiches/partenaire/{id}`) : la sienne si elle existe, sinon créée, cliente si le partenaire est d'un type client (client final, entreprise de construction) ou déjà facturé, prospect sinon ; société du groupe refusée (D18). Un technico-commercial la prend dans son portefeuille si personne ne la tient chez sa société ; tenue par un autre : refus 403 qui nomme le titulaire.

**Masquage** (critère du lot) : toutes les réponses passent les téléphones et courriels par `Masquage` sous la forme `{ valeur, masquee }` : liste et fiche (prospect et partenaire rattaché, contacts compris), aperçu et résultat d'import, prescripteurs (et leur contact), export (« Masqué »). Modifier une fiche sans voir le téléphone ne l'efface pas (`Masquage.AEnregistrer`). `POST /fiches/{id}/coordonnees` complète une coordonnée vide (téléphone, courriel, contact) : prospect, tout ou rien sans comparer à la valeur existante ; fiche rattachée, `CompleterCoordonneesAsync` et `AjouterContactAsync` du lot 1.

**Qualification** : statut prospect parmi nouveau, à qualifier, qualifié, abandonné ; seulement sur un prospect ; note « Prospect : Nouveau → À qualifier. » dans la chronologie. Liste : abandonnés exclus par défaut (`statut=tous` pour tout voir), archivés à part (`archives=true`).

**Chronologie** : comptes rendus appel, visite de chantier, rendez-vous, courriel, devis, relance, note (« changement de statut » réservé à l'application) ; 4000 caractères au plus ; date passée ou présente. Les traces de PROGIX ont un auteur nul et le nom « PROGIX ».

**Rattachement** (`Rattachement.RattacherAsync`, spécification 3.3) :

- À un partenaire choisi, ou à un partenaire créé (type « client final » par défaut) par `CreerAsync` avec l'identité, les coordonnées et le contact du prospect (pas de contact distinct pour une personne physique, ni s'il porte le nom de la société).
- ICE ou CIN déjà connu : pas de création, la fiche se rattache d'office au partenaire trouvé. Même nom ou téléphone : 409 confirmable, l'écran confirme la création ou choisit un des partenaires proposés.
- Partenaire existant : ses coordonnées vides se complètent avec celles du prospect, une à une (une coordonnée renseignée ne se remplace jamais) ; le contact du prospect s'ajoute s'il n'y figure pas sous le même nom.
- Après le rattachement : nom de la fiche = nom du partenaire, nature du partenaire ; contact et identité légale du prospect vidés ; l'identité complémentaire (forme juridique, capital, représentant, objet social, banque) reste sur la fiche.
- **Un partenaire n'a qu'une fiche** : s'il a déjà la sienne, le prospect y est réuni (affaires, chronologie, réclamations, demandes de plafond, ouvertures passent à la fiche du partenaire ; conditions et historique d'une société absente y passent ; société présente : seul un titulaire manquant est repris ; champs communs vides repris ; produits additionnés) puis supprimé. Refus si les deux fiches ont une ouverture de compte chez la même société. Réponse `reunie: true` et `ficheId` de la fiche finale.
- Déjà rattachée : refus.

**Passage client (D3)** : d'office dès la première facture non annulée du partenaire (lue par `IChiffreAffairesClients`, cessions exclues), vérifié au rattachement, à l'ouverture de la fiche et avant la liste des prospects ; `DevenuClientLe` = date de la première facture, note dans la chronologie. `Rattachement.PasserClient` sert aussi à la fin de l'ouverture de compte (lot 7). Alerte sans blocage sur la fiche : « Facturé chez X sans ouverture de compte terminée » pour chaque société facturée dont les conditions n'ont pas de `CompteOuvertLe`.

**Portefeuille et historique** (D2, D13) : un titulaire par fiche et par société ; chaque changement ferme la ligne ouverte la veille de la date d'effet (ou la retire si elle commençait le même jour) et en ouvre une nouvelle ; une désaffectation ferme sans ouvrir. Date d'effet passée ou présente. `Portefeuille.TitulaireA` donne le titulaire d'une date (attribution du CA, lot 9a). La région commerciale du membre de l'équipe se recopie sur des conditions qui n'en ont pas (règle d'Accroch'). Trace « Portefeuille BECOMAR : X (avant : Y). ».

**Import** (repris d'Accroch') : `.xlsx`, `.csv` ou `.txt`, 5 Mo et 2000 prospects au plus ; titre possible avant l'en-tête (première ligne qui porte au moins deux colonnes reconnues) ; colonnes dans tout ordre, synonymes d'Accroch' (Société, Nom complet, Téléphone WhatsApp, Prestations, Saisi par, ID, Remarque...) ; CSV « ; » ou « , », guillemets, lu en UTF-8 ou à défaut en Windows-1252.

- Sans société, le nom du contact devient le nom du prospect (particulier), sans contact à part. Courriel gardé seulement de la forme x@y.z. Produits reconnus par les mots d'Accroch' et par les libellés de la liste.
- Ligne ignorée et listée : même nom qu'une fiche, même nom plus haut dans le fichier, déjà dans PROGIX (ICE, CIN ou même nom, `DoublonsAsync`), valeur trop longue. Même téléphone qu'un partenaire : créée avec un avertissement.
- Commercial : la colonne « Commercial » (prénom et nom dans les deux ordres, ou adresse prenom.nom@...) ne compte que pour qui a `com_portefeuille`, parmi les commerciaux actifs non limités à l'autre société ; sinon le commercial par défaut choisi, sinon la personne elle-même si elle est commerciale ; les prospects restés sans titulaire sont comptés (`nonAffectes`).
- Source et précision choisies à l'import ; `ImportRef` = « source:référence » ; commentaire versé dans la note « Importé depuis fichier (précision). ».
- `confirmer` absent : aperçu seul (rien n'est écrit). `confirmer=true` : création des lignes « à créer », en une fois.

**Export** : Excel de la liste filtrée (mêmes filtres), une colonne de commercial par société visible, coordonnées masquées selon le droit, 10 000 lignes au plus.

**Prescripteurs** : partenaires de tout type (D12). Sans texte : types maître d'ouvrage, architecte, BET, BCT et tout partenaire cité dans une affaire ; avec texte : tout partenaire au nom approchant (200 au plus, limite de `RechercherAsync`). Création par `CreerAsync` (nature « autre », doublons de la fiche partenaire, 409 confirmable pour un doublon probable).

**Portefeuille clients** (`/clients`) : technico-commercial, ou filtre par commercial : ses fiches clientes ; direction : tous les clients de PROGIX (`ClientsAsync`, cessions exclues) avec leur fiche quand elle existe (`ficheId` nul sinon, la fiche se crée à l'ouverture).

## Constats et points pour le coordinateur

- `Rattachement` n'est pas enregistré dans `CommercialModule` (fichier gelé) : les points d'accès le construisent (`new Rattachement(db, ecriture, partenaires, chiffres)`), comme devront le faire les lots 6 (projet ou devis de vente créé depuis une affaire) et 7 (demande d'ouverture de compte, `PasserClient` à la fin). Un enregistrement `AddScoped<Rattachement>()` serait plus propre au prochain passage sur le module. `Portefeuille` et `ImportProspects` sont statiques.
- `Fiches.PourPartenaireAsync` (lot 0, gelé) crée toujours une fiche cliente ; `Rattachement.FichePourPartenaireAsync` (lot 5) suit D3 et BUSINESS_RULES 14 (cliente si type client ou facturé, prospect sinon). Les deux coexistent : à harmoniser au prochain passage sur `Fiches.cs`.
- Le passage client à la première facture n'est vérifié qu'à la lecture (fiche, liste des prospects, rattachement). La tâche nocturne `commercial-recalcul-affaires` (lot 6) pourrait aussi appeler `VerifierFacturesAsync` pour les fiches qu'on n'ouvre pas.
- Aucun index unique sur `fiches.CleDoublon` : deux créations simultanées du même nom passeraient toutes deux (contrôle applicatif seulement).
- `DoublonsAsync` signale un partenaire au même téléphone par son nom : un technico-commercial qui tape un numéro apprend quel partenaire le porte. Contrat du lot 1, laissé tel quel ; à trancher si le métier le juge sensible.
- Aucune migration, aucun fichier gelé touché.
