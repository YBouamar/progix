# Proposition : projets hors post-tension (lot 4 BECOMAR)

**Date** : 2026-12-12. **Statut** : questions tranchées le 2026-12-12 (section 4) ; étape 1 en cours.

Activités concernées : dalles alvéolées, planchers réticulés, charpente béton. Lot 4 de `docs/PROPOSITION_BECOMAR.md`.

## 1. Décisions déjà prises

| Sujet | Décision | Date |
|---|---|---|
| Réutilisation | Client, projet, entité, devis, contrat, bons de livraison, factures, paiements, documents signés servent à toutes les activités. | 2026-12-11 |
| Vente | Les planchers sont vendus au m². | 2026-12-11 |
| Étapes | Propres à chaque activité, réglées dans « Activités et étapes » : nom, ordre, fonctions qui valident, document exigé. Le suivi en 11 étapes reste propre à la post-tension. | 2026-12-11 |
| Fabrication | Passe par la production de l'usine (lot 3) : les éléments sont des articles produits, déclarés, mis en lot et testés. | 2026-12-12 |
| Devis | Comme la post-tension : mêmes écrans et même circuit (brouillon, relecture, validation, signature, variantes, échéances, remise). | 2026-12-12 |
| Suivi | Par zone ou niveau, comme une dalle en post-tension. | 2026-12-12 |
| Étapes de départ | Étude, validation par le bureau de contrôle, plans d'exécution, fabrication, livraison, pose, pour les trois activités, modifiables ensuite. | 2026-12-12 |

## 2. Ce que le code impose

- **Les 11 étapes sont codées** (`Etapes` dans `Projet/Domain/Etape.cs`) et utilisées dans 29 fichiers du serveur : commande usine, fiches d'auto-contrôle, de tension et d'injection, rapport d'écrasement, notifications, tableaux de bord, logistique, bons de livraison (une dalle se livre après l'étape 4). Les rendre paramétrables casserait la post-tension. **Choix proposé** : on n'y touche pas, et les autres activités ont un suivi à part, générique.
- **La dalle** porte les données ADAPT, l'étude, l'exécution et le chantier. Elle peut servir de **zone** pour les autres activités : numéro, bloc, immeuble, niveau, surface, dessinateur. Les champs propres à la post-tension y restent vides.
- **Le prix au m² du devis** se calcule avec les ancrages, les gaines et le ratio actif de la post-tension. Pour les autres activités, le prix au m² est saisi par zone (section 4).
- **Le bon de livraison de la post-tension** liste des dalles (zones) et leur surface. Il convient tel quel aux zones des autres activités, une fois l'étape « livraison » atteinte au lieu de l'étape 4.

## 3. Conception proposée

### 3.1 Activités

- Le projet reçoit une **activité** : post-tension (par défaut, et pour tous les projets existants), dalles alvéolées, plancher réticulé, charpente béton.
- Liste réglable dans « Activités et étapes » (Paramétrage) : on peut en ajouter, renommer, désactiver. La post-tension ne se modifie pas.
- L'activité se choisit à la création du projet et ne change plus une fois le premier devis validé.

### 3.2 Étapes d'une activité

Chaque étape a :

- un nom ;
- un ordre ;
- les **fonctions qui la réalisent** (cases à cocher parmi les fonctions de « Fonctions et droits ») ;
- un **document exigé**, facultatif : une catégorie de fichier, à déposer sur la zone avant de marquer l'étape faite ;
- une **nature** :
  - « simple » : faite par un clic ;
  - « fabrication » : faite quand des lots de production sont rattachés à la zone ;
  - « livraison » : ouvre la zone au bon de livraison ;
  - « pose » : réalisée par le chef de chantier choisi pour le projet, et close par un procès-verbal de fin de pose.

Les étapes s'enchaînent dans l'ordre, une zone à la fois, comme en post-tension. Le retour sur une étape faite se fait par le déverrouillage déjà existant, réservé au chef de projet.

Étapes de départ, les mêmes pour les trois activités :

1. étude ;
2. validation par le bureau de contrôle ;
3. plans d'exécution ;
4. fabrication (nature « fabrication ») ;
5. livraison (nature « livraison ») ;
6. pose (nature « pose »).

Une étape déjà franchie par une zone ne se supprime pas : elle se désactive.

### 3.3 Fabrication par la production (lot 3)

- **Articles :** chaque activité est liée à un ou plusieurs **articles produits** du catalogue (par exemple « Dalle alvéolée 20 cm », en m²).
- **Lots rattachés :** l'étape « fabrication » d'une zone se fait en y rattachant un ou plusieurs lots de production de ces articles, avec la quantité prise sur chaque lot. Elle est faite quand la quantité rattachée couvre la surface de la zone. Un lot non conforme aux essais ne peut pas être rattaché.
- **Sortie du stock :** à la livraison (bon de livraison émis), les quantités rattachées sortent du stock de l'usine (BECOMAR).
- **Projet porté par AFRICA PT :** la sortie passe par une cession BECOMAR vers AFRICA PT (lot 2), créée automatiquement.

### 3.4 Devis

- **Même circuit et mêmes écrans** que la post-tension. Une ligne par zone : surface, prix au m², remise, échéances, relecture, validation, signature, variantes.
- **Masqué pour ces activités :** l'import ADAPT et les colonnes propres à la post-tension (ratio actif, ratio passif, systèmes d'ancrage).
- **Prix au m² :** saisi librement par zone, sans calcul automatique.

### 3.5 Écrans touchés

- **Création du projet :** choix de l'activité.
- **Fiche du projet :**
  - en post-tension, rien ne change ;
  - pour une autre activité, l'onglet « Suivi » montre les étapes de l'activité, zone par zone, avec la fabrication et les lots rattachés ;
  - les onglets propres à la post-tension (commande usine, tension, injection) disparaissent.
- **Paramétrage :** « Activités et étapes ».
- **Tableaux de bord et listes :** filtre par activité.

## 4. Questions tranchées le 2026-12-12

| Question | Décision |
|---|---|
| Prix au m² des autres activités | Saisie libre du prix au m² par zone (dalle) dans le devis, sans calcul automatique. |
| Projet porté par AFRICA PT, fabriqué par BECOMAR | Cession automatique à la livraison (lot 2). |
| Lot non conforme aux essais | Interdit sur une zone. |
| Pose | Un chef de chantier choisi comme en post-tension ; un procès-verbal de fin de pose est nécessaire. |

## 5. Découpage en étapes, chacune testée avant la suivante

1. **Activités et étapes** (codée le 2026-12-12) : activité sur le projet (post-tension pour l'existant), écran de paramétrage des activités et de leurs étapes, choix de l'activité à la création.
2. **Suivi générique par zone** (codée le 2026-12-12) : onglet « Suivi » des autres activités, réalisation des étapes simples (fonctions, document exigé, ordre, déverrouillage).
3. **Devis des autres activités** (codée le 2026-12-12) : lignes par zone sans les champs de la post-tension, prix au m² saisi librement par zone.
4. **Fabrication** (codée le 2026-12-12) : articles liés à l'activité, rattachement des lots à la zone, étape « fabrication » faite automatiquement.
5. **Livraison et pose** (codée le 2026-12-12) : bon de livraison ouvert par l'étape « livraison », sortie du stock et cession automatique si le projet est porté par AFRICA PT ; pose par le chef de chantier choisi, avec procès-verbal de fin de pose ; puis contrat et facturation comme en post-tension.

