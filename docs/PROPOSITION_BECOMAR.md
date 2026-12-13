# BECOMAR dans PROGIX : proposition de périmètre

Document de travail du 2026-12-11. Rien n'est développé. Les points marqués **[hypothèse]** sont des propositions à valider ; les **[question]** attendent une réponse avant tout développement.

## 1. Contexte

AFRICA PT et BECOMAR appartiennent au même propriétaire, mais ce sont deux entités juridiques. BECOMAR fait de la post-tension comme AFRICA PT. Elle a aussi d'autres activités, d'après ses brochures :

- **Produits fabriqués à Berrechid** : poutrelles précontraintes, hourdis, dalles alvéolées, cassetones, blocs EPS, agglos, bordures, pavés autobloquants.
- **Solutions sur plan** : planchers réticulés (EPS ou cassetons), charpente en béton préfabriquée, dalles alvéolées.
- **Services** : renforcement et réparation de structures (BBR), inspection de structures (Aquila).
- **Laboratoire interne** : essais de compression, de durabilité, d'adhérence et d'étanchéité.

## 2. Décisions du 2026-12-11

| Sujet | Décision |
|---|---|
| Périmètre | PROGIX gère, en plus de la post-tension : les ventes de produits sur stock, les projets sur plan, les services et la production de l'usine. |
| Stock | **Un stock par entité** : chaque société a ses quantités et sa propre valeur de stock. |
| Produits BECOMAR pour un projet AFRICA PT | **Les deux cas** : soit BECOMAR facture directement le client, soit BECOMAR vend à AFRICA PT, qui revend au client. |
| Code d'entité | On garde `BBR` pour BECOMAR ; seul le libellé s'affiche. |

## 3. Ce qui existe déjà

**Sur `main`**

- Deux entités émettrices, `APT` (Africa PT / MK4) et `BBR` (BECOMAR), avec leur identité légale (ICE, RC, IF, RIB, logo) réglée dans le Paramétrage.
- Chaque projet porte une entité ; ses documents la reprennent.
- La numérotation est séparée par entité et par an.
- Un projet peut être réaffecté à l'autre entité, avec renumérotation de ses documents.
- La trésorerie se filtre par entité.
- Le stock de la logistique post-tension est suivi par entité.

**Sur la branche `negoce`** (retirée de `main` le 2026-11-24, jamais déployée)

- Catalogue d'articles, unités, catégories, fournisseurs, groupes de prix.
- Ventes directes : devis, commande, bons de livraison, factures, avoirs, paiements.
- Achats : commandes, réceptions en plusieurs fois, factures fournisseurs, paiements.
- Stock au coût moyen pondéré, avec un mouvement « Production » qui fait entrer directement en stock un article fabriqué.
- Les ventes, les paiements et les achats portent une entité. **En revanche, le stock et le coût moyen sont communs aux deux sociétés, ce qui contredit la décision « un stock par entité ».**

## 4. Proposition, en lots

Chaque lot commence par des maquettes à valider, comme pour le négoce.

### Lot 1 : réintégrer le négoce avec un stock par entité

Avancement (2026-12-12) : **lot terminé**. Négoce revenu et branché sur les fonctions dynamiques, stock et prix de vente par entité, tendons dans le stock unique (`docs/PROPOSITION_STOCK_TENDONS.md`) avec reprise de l'ancien stock de la logistique.

- Le **catalogue reste commun** : un hourdis H16 est le même article pour les deux sociétés. **[hypothèse]**
- La quantité, le coût moyen, le seuil d'alerte et le verrou de stock passent **par article et par entité** : nouvelle table de situation (article, entité), et chaque mouvement de stock porte son entité. Une nouvelle migration s'ajoute à celles de la branche, sans les modifier.
- Une vente ou un achat fait bouger le stock de **son** entité.
- Un inventaire se fait par entité.
- Les écrans du stock affichent un sélecteur d'entité, comme la trésorerie.
- [décidé 2026-12-11] **Prix de vente par entité** : chaque société a son prix, avec une action en un clic pour appliquer le même prix aux deux.
- [décidé 2026-12-11] **Les tendons entrent dans la gestion de stock**, et le stock de tendons de BECOMAR est distinct de celui d'AFRICA PT. Le stock de la logistique post-tension et celui du négoce ne font donc plus qu'un, tenu par entité.

### Lot 2 : ventes entre les deux sociétés

**Cas 1 : BECOMAR facture directement le client.** C'est déjà prévu : une vente directe peut porter une autre entité que celle du projet (règle du 2026-11-22). Rien à ajouter.

**Cas 2 : BECOMAR vend à AFRICA PT, qui revend au client.** Décisions du 2026-12-12 :

| Sujet | Décision |
|---|---|
| Moment de la cession | Libre : à la livraison au client ou à l'avance, pour constituer un stock chez AFRICA PT. |
| Fiches | Créées d'office : AFRICA PT cliente de BECOMAR, BECOMAR fournisseur d'AFRICA PT, marquées « société du groupe », reprises de l'identité légale du Paramétrage. |
| Côté AFRICA PT | La cession crée la commande d'achat, sa réception (entrée en stock au prix de cession) et la facture fournisseur, qui reprend le numéro et le montant de la facture BECOMAR et reste à payer. |
| Espèces | Le plafond par client et par mois s'applique, comme pour tout client. |
| Prix de cession | [décidé 2026-12-11] Le prix de vente BECOMAR de l'article, avec ou sans remise (de 0 à 100 %) : c'est le prix saisi sur la commande. |

Une cession est donc une vente directe ordinaire de BECOMAR à la fiche « AFRICA PT » ; chaque pièce émise chez BECOMAR a son reflet chez AFRICA PT. AFRICA PT revend ensuite par une vente directe ordinaire.

Étapes, chacune testée avant la suivante (les trois codées le 2026-12-12) :

1. **Fiches « société du groupe »** : la fiche client AFRICA PT et la fiche fournisseur BECOMAR sont créées au démarrage (ou une fiche existante de même ICE est adoptée) et suivent l'identité saisie dans Paramétrage > Entités. Leur identité ne se modifie pas ailleurs ; elles ne s'archivent pas et ne se désactivent pas. Badge « Société du groupe » dans les listes et les fiches.
2. **Bon de livraison** : un BL de BECOMAR à la fiche AFRICA PT crée chez AFRICA PT, dans la même opération, une commande d'achat à BECOMAR (une par commande BECOMAR) et sa réception, qui fait entrer les articles dans le stock d'AFRICA PT au prix du BL. Annuler le BL annule la réception et sort les articles du stock d'AFRICA PT (refus si ce stock ne les a plus). La commande d'achat ainsi créée ne se modifie pas à la main.
3. **Facture** : la facture de BECOMAR à AFRICA PT crée la facture fournisseur correspondante (même numéro, même montant TTC). L'annuler la supprime, refus si un paiement fournisseur la couvre déjà. Liens croisés entre les pièces des deux côtés.

**[décidé 2026-12-12]** Un avoir de BECOMAR sur une facture de cession n'a pas de reflet chez AFRICA PT ; le reste à payer d'AFRICA PT se calcule sur le total de la commande d'achat, comme pour tout achat. Les règlements restent saisis de chaque côté : le paiement d'AFRICA PT à BECOMAR (paiement fournisseur) et l'encaissement de BECOMAR (paiement client) ne se créent pas l'un l'autre.

### Lot 3 : production de l'usine

**Version 1**, décisions du 2026-12-11 et du 2026-12-12 :

| Sujet | Décision |
|---|---|
| Déclaration | Une par jour, par ligne et par article produit : quantité bonne, quantité rebutée, numéro de lot. |
| Stock | La quantité bonne entre dans le stock de BECOMAR au coût moyen saisi sur l'article. |
| Rebut | Suivi hors stock : il sert au taux de rebut par article et par mois. |
| Lignes de production | Une liste de lignes ou d'ateliers réglable, choisie sur chaque déclaration. |
| Correction | Annulation avec motif : les articles ressortent du stock (refus si le stock ne les a plus), puis une nouvelle déclaration. |
| Essais du laboratoire | Rattachés aux lots dès la version 1 (traçabilité pour la marque NM). |
| Fonctions | Responsable de production, responsable qualité et magasinier ; qui déclare quoi se règle dans « Fonctions et accès ». |

Étapes, chacune testée avant la suivante :

1. **Lignes et déclarations** : liste des lignes de production (Paramétrage du négoce), déclarations avec numéro PRD par an, entrée en stock, annulation, taux de rebut par article et par mois. Les trois nouvelles fonctions et leurs droits d'origine.
2. **Essais du laboratoire** (codée le 2026-12-12) : sur chaque lot, des essais d'un type réglable dans la configuration (unité, âge, bornes, catégories d'articles), saisis par le responsable qualité ; conformité calculée avec les bornes ou saisie sans borne ; statut du lot ; une déclaration qui a des essais actifs ne s'annule pas avant eux. Liste de départ inventée, à remplacer par celle de l'usine.

**[décidé 2026-12-12, étape 1 codée]** Le numéro de lot est automatique : code de l'article, date (AAMMJJ) et rang du jour, par exemple HOU-16-261211-1. Droits d'origine validés : le responsable de production déclare, annule et règle les lignes ; le responsable qualité et le magasinier consultent les déclarations ; le magasinier a les droits du gestionnaire de stock sur le négoce (stock, réceptions, livraisons).

**Version 2, si besoin :**

- Ordres de fabrication planifiés.
- Nomenclatures (ciment, gravette, acier, torons) et consommation des matières premières.
- Coût de revient calculé plutôt que saisi.

### Lot 4 : projets sur plan hors post-tension

Il s'agit des dalles alvéolées, des planchers réticulés et de la charpente béton.

- On réutilise ce qui sert déjà à la post-tension : client, projet, entité, devis, contrat, bons de livraison, factures, paiements, documents signés.
- Le projet reçoit un **type d'activité** : post-tension, dalles alvéolées, plancher réticulé ou charpente béton. Le suivi en 11 étapes reste propre à la post-tension.
- Chaque autre activité a ses étapes. Proposition de départ, à corriger : étude, validation par le bureau de contrôle, plans d'exécution, fabrication, livraison, pose. **[hypothèse]**
- [décidé 2026-12-11] Les planchers sont vendus au m². Les étapes des autres activités ne sont pas connues : elles se paramètrent dans « Activités et étapes » (nom, ordre, fonctions qui valident, document exigé).
- [décidé 2026-12-12] La fabrication passe par la production du lot 3 ; le devis suit le circuit de la post-tension ; le suivi se fait par zone ou niveau ; les étapes de départ valent pour les trois activités. Conception détaillée et questions restantes : `docs/PROPOSITION_ACTIVITES.md`.

### Lot 5 : services

Il s'agit du renforcement, de la réparation et de l'inspection.

- C'est un projet de type « prestation » : devis au forfait ou au métré, intervention planifiée, rapport remis au client, facture.
- [décidé 2026-12-12] Les services sont des activités du lot 4 : devis au forfait, au m² ou dans une autre unité ; équipe dédiée (ingénieurs et techniciens) et partenaires BBR, Aquila désignés sur le projet ; rapport d'inspection, procès-verbal de fin de travaux et documents réglables ; bon d'intervention pour facturer ; date prévue par zone. Conception : `docs/PROPOSITION_SERVICES.md`.

### Points transversaux

- [décidé 2026-12-12, code] Un compte peut être limité à une seule société (Paramétrage > Utilisateurs) : voir BUSINESS_RULES, « Compte limité à une société ».
- [décidé 2026-12-12, code] Les tableaux de bord (accueil, direction), les statistiques des paiements et les listes des projets et des devis se filtrent par société et par activité.
- [décidé 2026-12-12, remplacé le 2026-12-13] ~~L'application Accroch' ne lit pas PROGIX pour l'instant.~~ Accroch' devient le module Commercial de PROGIX (`docs/PROPOSITION_COMMERCIAL.md`).

## 5. Ordre proposé

1. Lot 1 : réintégrer le négoce avec un stock par entité. La base est prête ; c'est le plus utile tout de suite.
2. Lot 2 : ventes entre les deux sociétés.
3. Lot 3 : production, version 1.
4. Lots 4 et 5, une fois les étapes de chaque activité décrites par le métier.
