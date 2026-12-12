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

Avancement (2026-12-12) : étape 1 faite, le négoce est revenu tel quel, branché sur les fonctions dynamiques ; étape 2 faite, le stock est tenu par entité ; étape 3 faite, le prix de vente est fixé par entité. Reste : tendons dans le stock, proposition dans `docs/PROPOSITION_STOCK_TENDONS.md` (à valider).

- Le **catalogue reste commun** : un hourdis H16 est le même article pour les deux sociétés. **[hypothèse]**
- La quantité, le coût moyen, le seuil d'alerte et le verrou de stock passent **par article et par entité** : nouvelle table de situation (article, entité), et chaque mouvement de stock porte son entité. Une nouvelle migration s'ajoute à celles de la branche, sans les modifier.
- Une vente ou un achat fait bouger le stock de **son** entité.
- Un inventaire se fait par entité.
- Les écrans du stock affichent un sélecteur d'entité, comme la trésorerie.
- [décidé 2026-12-11] **Prix de vente par entité** : chaque société a son prix, avec une action en un clic pour appliquer le même prix aux deux.
- [décidé 2026-12-11] **Les tendons entrent dans la gestion de stock**, et le stock de tendons de BECOMAR est distinct de celui d'AFRICA PT. Le stock de la logistique post-tension et celui du négoce ne font donc plus qu'un, tenu par entité.

### Lot 2 : ventes entre les deux sociétés

**Cas 1 : BECOMAR facture directement le client.** C'est déjà prévu : une vente directe peut porter une autre entité que celle du projet (règle du 2026-11-22). Rien à ajouter.

**Cas 2 : BECOMAR vend à AFRICA PT, qui revend au client.**

- AFRICA PT est enregistrée comme cliente de BECOMAR, et BECOMAR comme fournisseur d'AFRICA PT. Les deux fiches sont marquées « société du groupe ». **[hypothèse]**
- Une action « Cession à AFRICA PT » sur une commande de BECOMAR crée en une fois les deux côtés :
  - chez BECOMAR, la vente (BL et facture BECOMAR) et la sortie de stock ;
  - chez AFRICA PT, la commande d'achat reçue et l'entrée en stock au prix de cession.
- AFRICA PT revend ensuite par une vente directe ordinaire.
- Le plafond des espèces ne s'applique pas entre les deux sociétés. **[hypothèse]**
- [décidé 2026-12-11] Prix de cession : le prix de vente de l'article chez BECOMAR, avec ou sans remise (de 0 à 100 %).
- **[question]** La cession se fait-elle au moment de la livraison au client, ou avant, pour constituer un stock chez AFRICA PT ?

### Lot 3 : production de l'usine

**Version 1 :**

- Une déclaration de production par jour et par article : quantité produite, quantité rebutée et numéro de lot.
- L'entrée en stock se fait chez BECOMAR au coût moyen saisi sur l'article, comme dans la branche.

**Version 2, si besoin :**

- Ordres de fabrication planifiés.
- Nomenclatures (ciment, gravette, acier, torons) et consommation des matières premières.
- Coût de revient calculé plutôt que saisi.

[décidé 2026-12-11] Nouvelles fonctions : responsable de production, responsable qualité et magasinier. Qui déclare quoi se règle dans « Fonctions et accès ».

**[question]** Les essais du laboratoire doivent-ils être rattachés aux lots ? La traçabilité compte pour la marque NM.

**[question]** Faut-il suivre les lignes ou les ateliers de production ?

### Lot 4 : projets sur plan hors post-tension

Il s'agit des dalles alvéolées, des planchers réticulés et de la charpente béton.

- On réutilise ce qui sert déjà à la post-tension : client, projet, entité, devis, contrat, bons de livraison, factures, paiements, documents signés.
- Le projet reçoit un **type d'activité** : post-tension, dalles alvéolées, plancher réticulé ou charpente béton. Le suivi en 11 étapes reste propre à la post-tension.
- Chaque autre activité a ses étapes. Proposition de départ, à corriger : étude, validation par le bureau de contrôle, plans d'exécution, fabrication, livraison, pose. **[hypothèse]**
- [décidé 2026-12-11] Les planchers sont vendus au m². Les étapes des autres activités ne sont pas connues : elles se paramètrent dans « Activités et étapes » (nom, ordre, fonctions qui valident, document exigé).
- **[question]** La fabrication de ces éléments passe-t-elle par la production du lot 3, ou reste-t-elle propre au projet ?

### Lot 5 : services

Il s'agit du renforcement, de la réparation et de l'inspection.

- C'est un projet de type « prestation » : devis au forfait ou au métré, intervention planifiée, rapport remis au client, facture.
- **[question]** Quelles étapes et quels documents (rapport d'inspection, procès-verbal de fin de travaux) ? Qui intervient (équipes internes, partenaires BBR et Aquila) ?

### Points transversaux

- **[question]** Certains utilisateurs ne travaillent-ils que pour une seule société ? Si oui, il faudrait limiter les droits par entité : aujourd'hui, toute personne voit les deux.
- Les tableaux de bord et les statistiques devront se filtrer par entité et par activité.
- **[question]** L'application Accroch' (actions commerciales de BECOMAR) devra-t-elle lire ces données dans PROGIX ?

## 5. Ordre proposé

1. Lot 1 : réintégrer le négoce avec un stock par entité. La base est prête ; c'est le plus utile tout de suite.
2. Lot 2 : ventes entre les deux sociétés.
3. Lot 3 : production, version 1.
4. Lots 4 et 5, une fois les étapes de chaque activité décrites par le métier.
