# Proposition : les tendons dans le stock (lot 1 BECOMAR, étape 4)

Rédigée le 2026-12-12. Décision de départ (Yassine, 2026-12-11) : les tendons entrent dans la gestion de stock, le stock de tendons de BECOMAR est distinct de celui d'AFRICA PT, et le stock de la logistique post-tension et celui du négoce ne font plus qu'un, tenu par entité.

Avancement (2026-12-12) : les trois étapes sont faites. À la mise en ligne, faire la reprise (onglet « État de stock » de la logistique, par le directeur) avant tout envoi au chantier, et l'essayer d'abord sur la copie de la base de progixx.bacybrains.com. Écart avec le § 3 : pour que les corrections futures soient justes, la consommation des commandes déjà envoyées est rattachée à chacune (l'entrée de départ l'inclut, le stock net reste l'ancien restant) ; ce n'est pas une reprise de l'historique ligne à ligne. Les réponses de Yassine (2026-12-12) sont reportées au § 3 ; elles priment sur le reste du texte.

## 1. Ce qui existe aujourd'hui

Deux stocks, deux logiques.

| | Logistique post-tension (module Projets) | Négoce (module Négoce) |
|---|---|---|
| Articles | Codes fixes : toron (m), gaine par système (m), ancrage par système (unité), accessoires du paramétrage | Catalogue (catégories, unités) ; le toron T15,7 y existe déjà, en tonnes, catégorie « Post-tension » |
| Calcul | Restant = stock initial + mouvements manuels − consommé ; le consommé est **recalculé à chaque lecture** à partir des commandes usine envoyées au chantier | Somme de **mouvements enregistrés**, chacun lié à sa pièce (réception, bon de livraison) |
| Entité | Celle du projet de la commande | Celle du document, ou choisie pour un mouvement saisi |
| Valeur | Aucune | Coût moyen pondéré |
| Stock insuffisant | Le restant peut devenir négatif ; l'article passe « stock bas » | Une sortie au-delà du stock est refusée |
| Écrans | Logistique, onglet « État de stock » ; alertes « Stock bas » des tableaux de bord logistique et direction | Négoce, page « Stock » |

## 2. Proposition

### Un seul stock : celui du négoce

Le stock du négoce devient le seul stock. La logistique n'a plus de stock propre.

- **Articles post-tension dans le catalogue**, catégorie « Post-tension » :
  - toron T15,7 (existe déjà, en tonnes, 1,18 kg par mètre) ;
  - gaine S1, S2, S3, S4, S7, S9, S12, S15 (mètre) ;
  - ancrage S1 à S15, mêmes systèmes (unité).

  Ils sont créés d'office, comme le toron aujourd'hui.
- **Accessoires** : chaque accessoire du paramétrage de la logistique est rattaché à un article du catalogue, créé à la reprise. Un accessoire hors catalogue saisi dans une commande ne touche toujours pas le stock.
- **Sortie à l'envoi au chantier** (règle actuelle gardée) :
  - Quand une commande usine passe à « Envoyée au chantier », le négoce enregistre ses sorties dans le stock de l'entité du projet, liées à la commande (pièce « commande usine »).
  - Le toron sort en tonnes (mètres de toron × 1,18 kg). La gaine sort en mètres, les ancrages à l'unité.
- **Correction automatique** : une commande envoyée puis modifiée, annulée ou remise « À préparer » donne un mouvement de correction de la différence. Le stock consommé par une commande reste donc toujours égal à ce qu'elle contient, comme aujourd'hui.
- **Échange entre modules** : la logistique demande au négoce, par une interface du noyau commun (règle des modules), « la consommation de la commande X doit être celle-ci ». Le négoce enregistre l'écart, et ne fait rien si rien n'a changé.
- **Achats** : le toron, la gaine et les ancrages s'achètent par les commandes d'achat du négoce. Les réceptions donnent enfin un coût moyen aux stocks de post-tension.

### Écrans

- **Logistique, onglet « État de stock »** [décidé 2026-12-12] : il reste dans le menu Logistique, mais affiche le stock unique (même écran que la page Stock du négoce), limité à la catégorie « Post-tension ».
- **Stock en mètres et en tonnes** : le toron s'affiche en tonnes, avec l'équivalent en mètres à côté. C'est l'unité que la logistique lit aujourd'hui.
- **Consommation par système** : le détail du toron par système, affiché aujourd'hui, se garde dans l'historique des mouvements du toron.
- **Alertes « Stock bas »** des tableaux de bord logistique et direction : elles lisent le stock du négoce (seuils par entité).
- **Droits** : saisir un mouvement à la main demande la fonctionnalité « Stock et mouvements » du négoce. Le gestionnaire de stock et le chef de projet l'ont déjà. Le responsable logistique ne la reçoit pas [décidé 2026-12-12] ; elle reste réglable dans « Fonctions et droits ».

## 3. Points tranchés le 2026-12-12

Réponses de Yassine : 1 (b) envoi bloqué ; 2 (a) inventaire de départ ; 3 (b) coût saisi à la reprise ; 4 onglet gardé dans la logistique, affichant le stock unique limité à la post-tension ; 5 non, pas de mouvements manuels pour le responsable logistique.

Conséquences de l'envoi bloqué :

- Une commande ne passe à « Envoyée au chantier » que si le stock de l'entité du projet couvre toute sa consommation (toron, gaine, ancrages, accessoires du catalogue). Le refus nomme chaque article qui manque et la quantité.
- La modification d'une commande déjà envoyée qui augmente sa consommation est refusée de la même façon si le stock ne suffit pas. Une baisse, une annulation ou un retour à « À préparer » ne sont jamais bloqués : ils remettent du stock.
- Le stock de post-tension doit donc être juste avant la mise en service : l'inventaire de départ de la reprise est à faire soigneusement, entité par entité, sinon des envois seront bloqués à tort.

Questions telles que posées :

1. **Stock insuffisant à l'envoi d'une commande usine.** Aujourd'hui l'envoi n'est jamais bloqué, le restant peut devenir négatif. Le négoce, lui, refuse une sortie au-delà du stock. Propositions :
   - (a) **ne pas bloquer l'envoi**, laisser le stock passer en négatif et le signaler (recommandé : un chantier n'attend pas une saisie de stock en retard) ;
   - (b) bloquer l'envoi tant que le stock ne suffit pas.
2. **Reprise du stock actuel de la logistique** (s'il est tenu en production) :
   - (a) **un inventaire de départ par entité et par article**, égal au restant calculé le jour de la reprise, avec le motif « Reprise du stock de la logistique ». L'historique des anciens mouvements reste en lecture dans la base, sans être repris ligne à ligne. Les commandes déjà envoyées ne sont pas rejouées : leur consommation est déjà dans le restant (recommandé) ;
   - (b) reprendre ligne à ligne le stock initial, chaque mouvement manuel et la consommation de chaque commande déjà envoyée (historique complet, mais beaucoup de mouvements anciens) ;
   - (c) aucune reprise : le stock de post-tension repart de zéro.
3. **Valeur du stock repris** : le stock de la logistique n'a pas de coût.
   - (a) reprise à coût nul, le coût moyen se forme aux réceptions suivantes ;
   - (b) saisie d'un coût unitaire par article au moment de la reprise, par une personne qui a le droit sur les prix d'achat (recommandé, sinon la valeur du stock reste faussée jusqu'à épuisement du stock repris).
4. **L'onglet « État de stock » de la logistique** : le supprimer au profit de la page Stock du négoce filtrée (recommandé : un seul écran à tenir), ou le garder comme vue limitée.
5. **Le responsable logistique** doit-il pouvoir saisir des mouvements de stock à la main, comme aujourd'hui ? Il faut alors lui donner « Stock et mouvements » en ajout et modification dans sa fonction d'origine.

## 4. Découpage proposé, chaque étape testable

1. Articles de post-tension dans le catalogue et rattachement des accessoires ; interface « consommation d'une commande » côté négoce, avec ses tests.
2. Branchement de la logistique : envoi, modification, annulation et retour à « À préparer » d'une commande appellent le négoce ; tableaux de bord sur le stock du négoce.
3. Reprise des données de la logistique selon la réponse 2, puis retrait de l'ancien calcul et de l'onglet selon la réponse 4.

## 5. Risques

- **Deux enregistrements** (état de la commande, mouvements du négoce) dans deux bases de modules différentes. Ordre retenu :
  - le négoce enregistre d'abord ;
  - si l'état de la commande échoue ensuite, la correction automatique remet le stock juste au prochain enregistrement de la commande ;
  - un contrôle quotidien (tâche Hangfire) peut recaler les écarts.
- **Unités** : le toron passe des mètres aux tonnes. Les seuils actuels en mètres doivent être convertis à la reprise.
- **Production** : la reprise touche des données réelles. Elle s'essaie d'abord sur la copie de la base prévue pour progixx.bacybrains.com.
