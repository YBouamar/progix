# Fonctions dynamiques

Catalogue validé par Yassine le 2026-12-11, établi à partir du code actuel (environ 230 contrôles par rôle côté API, 290 côté écrans).
Il est codé dans `backend/src/Progix.SharedKernel/Droits.cs`, qui fait foi en cas d'écart avec ce document.

**Avancement** : les quatre étapes sont faites. Ni l'API ni les écrans ne lisent plus de code de rôle, et les fonctions se créent et se règlent dans Paramétrage, onglet « Utilisateurs et accès », bloc « Fonctions et droits ».

## Ce qui change

Aujourd'hui, une fonction créée reprend une **fonction de référence** parmi les quatorze d'origine (directeur, chef de projet...) et ne règle que des **modules** en lecture ou écriture. Les validations, signatures, affectations et listes de personnes restent liées aux codes de rôle écrits dans le code.

Demain :

1. **Une fonction est une liste de droits**, sans fonction de référence. Les quatorze fonctions d'origine deviennent des fonctions comme les autres, modifiables, avec exactement leurs droits d'aujourd'hui (migration).
2. **Chaque fonctionnalité détaillée** reçoit un niveau parmi :
   - **Aucun** : invisible ;
   - **Consultation** : voir ;
   - **Ajout et modification** : créer et modifier ;
   - **Ajout, modification et suppression** : tout, y compris supprimer. Un document émis (facture, avoir, bon de livraison, contrat, courrier, encaissement) ne se supprime jamais : son **annulation avec motif** est une action à part.
3. **Les actions ponctuelles** (valider, signer, déverrouiller, affecter...) sont des fonctionnalités à cocher : **autorisé** ou non.
4. **Les qualités** disent dans quelles listes une personne apparaît (proposée comme ingénieur, dessinateur, chef de chantier...). Elles remplacent les listes construites aujourd'hui par code de rôle.
5. **Le périmètre** : « Seulement ses affectations » limite la personne aux projets, dalles ou devis qui lui sont affectés (ce que vivent aujourd'hui l'ingénieur, le dessinateur, le chef de chantier et le chef de région).
6. **La page d'arrivée** se choisit sur la fonction.
7. **Accès complet** : une case réservée, qui donne tout. Elle remplace la protection actuelle du directeur : au moins une personne active doit toujours l'avoir, pour que personne ne s'enferme dehors.

## Catalogue des fonctionnalités

Abréviations des fonctions d'origine, utilisées pour la migration : DIR directeur, CP chef de projet, RA responsable administratif, ADM administrateur, COM agent commercial, IC ingénieur en chef, ING ingénieur, DC dessinateur en chef, DES dessinateur, RL responsable logistique, RC responsable chantier, CC chef de chantier, CR chef de région, GS gestionnaire de stock, RACH responsable d'achats, RVD responsable de ventes directes.

Niveaux : **C** consultation, **M** ajout et modification, **S** ajout, modification et suppression, **✓** autorisé. DIR a l'accès complet et n'est pas répété.

### Projets

| Fonctionnalité | Niveaux d'aujourd'hui (migration) |
|---|---|
| Projets : liste, fiches et éléments du projet | M : CP, RA, ADM, COM, IC, ING, DC, DES, RL |
| Fiche du projet : création et modification | M : CP, RA, ADM, IC, ING |
| Supprimer un projet non engagé | ✓ CP, IC, ING |
| Supprimer un projet engagé, restaurer | ✓ CP |
| Bloquer et débloquer un projet | (DIR seul) |
| Tableau de bord de la direction | C : CP, RA, ADM |
| Changer d'entité (avant contrat signé et chantier commencé) | ✓ CP, RA, IC, ING |
| Changer d'entité sans condition | ✓ CP, RA |
| Dalles du projet | S : CP, RA, ADM, IC, ING |
| Import des fichiers ADAPT | ✓ CP, RA, IC, ING |
| Équipe et partenaires du projet | M : CP, RA, ADM |
| Prix forfaitaires (projet et grille) | M : CP, RA, IC, ING |
| Types de construction | S : CP, IC, ING |
| Niveaux des dalles | S : CP, IC, ING |
| Commerciaux proposés | S : CP, ADM, IC, ING |

### Commercial

| Fonctionnalité | Niveaux d'aujourd'hui |
|---|---|
| Voir les montants | ✓ CP, RA, ADM, IC, ING |
| Clients et partenaires (et leur import) | S : CP, RA, ADM, IC, ING |
| Devis | S : CP, RA, IC, ING ; C : ADM |
| Relecture interne d'un devis | ✓ CP |
| Valider un devis (accord du client) et le signer | ✓ CP, RA |
| Rejeter un devis | ✓ CP, RA |
| Paramètres des devis (validité, modalités, échéances) | M : CP (le responsable administratif était bloqué par le paramétrage général) |
| Pré-exécution | M : CP, RA, IC, ING ; C : ADM |
| Valider et rouvrir une pré-exécution | ✓ CP, RA, IC, ING |

### Contrats, courriers et finances

| Fonctionnalité | Niveaux d'aujourd'hui |
|---|---|
| Contrats | M : CP, RA, ADM, IC, ING |
| Déposer le contrat signé du client | ✓ CP, RA, ADM |
| Annuler un contrat | ✓ CP, RA |
| Courriers | M : CP, RA, ADM, IC, ING |
| Annuler un courrier | ✓ CP, RA |
| Établir les attestations | ✓ CP, RA |
| Bons de livraison | M : CP, RA, ADM |
| Factures et avoirs | M : CP, RA, ADM |
| Annuler un avoir | ✓ CP, RA |
| Paiements et encaissements | M : CP, RA, ADM ; C : IC, ING |
| Annuler un paiement ou un encaissement | ✓ CP, RA |
| Dépenses de dalle | M : CP, RA, ADM, RC, CC, CR (la consultation n'était ouverte à personne d'autre) |
| Annuler une dépense | ✓ CP, RA |
| Trésorerie et dépenses générales | M : CP, RA, ADM |
| Entités (sociétés émettrices) | M : CP (même cas) |

### Technique

| Fonctionnalité | Niveaux d'aujourd'hui |
|---|---|
| Études des dalles | M : CP, IC, ING |
| Affecter les ingénieurs | ✓ CP, IC |
| Charge des ingénieurs | C : CP, IC |
| Avis de conformité | ✓ CP, RA |
| Exécution des dalles (plans EXE et MODIF) | M : CP, DC, DES |
| Affecter les dessinateurs | ✓ CP, DC |
| Performance des dessinateurs (modification : paramètres de l'évaluation) | M : CP ; C : DC |
| Performance des ingénieurs | C : CP, IC |

### Chantier

| Fonctionnalité | Niveaux d'aujourd'hui |
|---|---|
| Suivi des chantiers | M : CP, RC, CC, CR |
| Affecter les chefs de chantier, régions | ✓ CP, RC |
| Étape 1, plans d'exécution | ✓ CP, DC, DES |
| Étape 2, validation BCT | ✓ CP, IC, ING, RA, ADM |
| Étapes 3, 5, 6, 7 (coffrage, précontrainte, réception de dalle, coulage) | ✓ CP, RC, CC, CR |
| Étape 4, commande usine | ✓ CP, RL |
| Étape 8, rapport d'écrasement | ✓ CP, RC, CC, CR, IC, ING |
| Étapes 9 et 10, mise en tension et injection | ✓ CP, RC, CC, CR |
| Étape 11, réception finale | ✓ CP, RC, CC, CR, RA |
| Validation technique des étapes | ✓ CP |
| Validation administrative des étapes | ✓ RA |
| Validation du responsable des chantiers | ✓ RC |
| Déverrouiller une étape | ✓ CP |
| Paramètres de mise en tension et d'injection | M : CP |
| Auto-contrôle | M : CP, RC, CC, CR |

Chaque étape se règle à part dans l'écran, même si le tableau les regroupe.

### Logistique

| Fonctionnalité | Niveaux d'aujourd'hui |
|---|---|
| Commandes usine et stock | M : CP, RL, GS |
| Saisir une commande | ✓ CP, RL |
| Préparer une commande | ✓ CP, RL, GS |
| Réceptionner une commande | ✓ CP, RL, GS, RC, CC, CR |
| Annuler une commande | ✓ CP, RL, RC |

### Administration

| Fonctionnalité | Niveaux d'aujourd'hui |
|---|---|
| Utilisateurs | S : CP |
| Fonctions et droits | S : CP |
| Personnel (ingénieurs et dessinateurs) | M : CP, ADM |
| Paramétrage général | M : CP, RL |
| Supprimer un fichier déposé par un autre | ✓ CP |
| Recevoir les courriels de la direction | (DIR seul) |

### Ventes directes, achats et stock (version 3 du catalogue, 2026-12-12)

Reprise telle quelle de la grille du négoce validée le 2026-11-22. Les annulations y deviennent des actions à part, ouvertes à ceux qui écrivaient sur les documents concernés : l'accès reste le même. RACH et RVD sont deux fonctions d'origine ajoutées une seule fois, quand la base passe à la version 3 ; supprimées ensuite, elles ne reviennent pas.

| Fonctionnalité | Niveaux d'aujourd'hui |
|---|---|
| Articles, catégories et unités | M : RACH, RVD, CP, RA, ADM ; C : GS |
| Prix d'achat et coût moyen | S : RACH ; C : RA, CP |
| Groupes de clients et prix de vente | S : RVD, CP, RA, ADM |
| Devis et commandes de vente | S : RVD, CP, RA, ADM ; C : GS |
| Bons de livraison de vente directe | M : RVD, GS, CP, RA, ADM |
| Factures, avoirs et encaissements de vente directe | M : RVD, CP, RA, ADM |
| Annuler un document de vente directe | ✓ RVD, GS, CP, RA, ADM |
| Fournisseurs | M : RACH, CP ; C : GS, RA |
| Commandes d'achat | M : RACH, CP ; C : GS, RA |
| Réceptions d'achat | M : RACH, GS, CP |
| Paiements et factures fournisseur | S : RACH, RA, CP |
| Annuler une commande ou un paiement d'achat | ✓ RACH, RA, CP |
| Stock et mouvements | M : GS, CP ; C : RACH, RVD, RA, ADM |

Une fonction réglée à la main avant la version 3 reçoit ces fonctionnalités à « aucun » : elles se règlent dans « Fonctions et droits ».

### Activités et étapes (version 6 du catalogue, 2026-12-12)

Lot 4 BECOMAR. Fonctionnalité « Activités et étapes (projets hors post-tension) », groupe Administration : S : CP. La liste se lit sans droit (création de projet) ; seule sa modification dépend de la fonctionnalité. Les fonctions qui réalisent chaque étape d'activité se choisissent sur l'étape elle-même, pas dans le catalogue.

### Production de l'usine (version 4 du catalogue, 2026-12-12)

Lot 3 BECOMAR. Trois fonctions d'origine ajoutées une seule fois, quand la base passe à la version 4 : responsable de production (RPROD), responsable qualité (RQ) et magasinier (MAG). Niveaux d'origine validés le 2026-12-12, réglables dans « Fonctions et droits ».

| Fonctionnalité | Niveaux d'origine |
|---|---|
| Déclarations de production et taux de rebut | M : RPROD, CP ; C : RQ, MAG, GS, RACH, RVD, RA, ADM |
| Annuler une déclaration de production | ✓ RPROD, CP |
| Lignes de production | S : RPROD, CP |
| Essais du laboratoire sur les lots (version 5) | S : RQ, CP ; C : RPROD, MAG, GS, RA, ADM |
| Types d'essais du laboratoire (version 5) | S : RQ, CP |

Sur le négoce, MAG reçoit les mêmes niveaux que GS ; RPROD et RQ consultent les articles, RPROD consulte aussi le stock. Une fonction réglée à la main avant la version 4 (ou 5 pour les essais) reçoit ces fonctionnalités à « aucun ». Annuler un essai demande le niveau suppression sur les essais.

### Qualités et périmètre

| Qualité | Fonctions d'origine |
|---|---|
| Proposé comme ingénieur | IC, ING |
| Proposé comme dessinateur | DC, DES |
| Proposé comme chef de chantier | CC |
| Proposé comme chef de région | CR |
| Proposé comme responsable des chantiers (fiches de tension) | RC |
| Proposé comme commercial | COM |
| Seulement ses affectations | ING, DES, CC, CR, COM |

Pages d'arrivée reprises : chantier pour RC, CC, CR ; études pour IC, ING ; exécution pour DC, DES ; logistique pour RL, GS ; accueil pour les autres.

## Déroulement proposé

1. **Socle** : catalogue dans le code, table des droits par fonction, migration des quatorze fonctions d'origine et des fonctions déjà créées, service de contrôle. Un test vérifie, fonctionnalité par fonctionnalité, que chaque fonction d'origine garde exactement ses accès.
2. **API** : remplacement des contrôles par rôle, module par module.
3. **Écrans** : menus, boutons et sections suivent les droits ; plus aucun code de rôle dans les écrans.
4. **Écran « Fonctions et droits »** : créer, renommer, dupliquer une fonction ; grille des fonctionnalités avec les quatre niveaux ; qualités, périmètre, page d'arrivée.

Règles de l'écran (étape 4) :

- Gérer les fonctions demande la fonctionnalité « Fonctions et droits » : consultation pour voir, ajout et modification pour créer et régler, suppression pour supprimer.
- Une fonction se crée vide ou en copie d'une autre (droits, qualités, périmètre, page d'arrivée). Son code est généré (`fonction_...`), son nom doit être unique.
- Une fonction réglée à la main n'est plus remise aux droits d'origine quand le catalogue évolue (`ReglageManuel`) : une nouvelle fonctionnalité y arrive à « aucun ».
- Seule une personne à accès complet modifie une fonction à accès complet ou donne cet accès. Au moins une personne active garde l'accès complet. On ne peut pas retirer à sa propre fonction le droit de gérer les fonctions.
- Une fonction portée par des utilisateurs ne se supprime pas. Les fonctions d'origine peuvent être renommées ou supprimées comme les autres ; le démarrage ne les recrée plus si la table des fonctions n'est pas vide.

Les nouvelles fonctions décidées (responsable de production, responsable qualité, magasinier) se créeront depuis cet écran ; leurs fonctionnalités arriveront avec les modules production, qualité et stock.
