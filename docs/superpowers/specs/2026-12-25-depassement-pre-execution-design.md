# Dépassement du devis en pré-exécution : comparaison élargie et validation avant l'exécution

Demandé par Yassine le 2026-12-25 : « compare aussi le ratio passif et le nombre d'ancrage, et afficher en cas d'écart. En cas d'écart : si pré-exécution coûte plus cher que le devis il faut la validation du responsable administratif ou le chef de projet avant de passer à l'exécution. »
Production (`main`) d'abord, report sur `refonte-interface` ensuite. « Choix » : précision ajoutée par Claude, à noter « À confirmer » dans BUSINESS_RULES.

## A. Deux grandeurs de plus dans la comparaison
1. **Ratio passif** (kg/m²) et **nombre d'ancrages**, par dalle et au total, même convention : devis moins pré-exécution.
2. **Affichés seulement en cas d'écart**, avec les deux valeurs comparées. Les ancrages donnent le total et le détail par type (S4, S7...) des types qui diffèrent. Choix : pas de colonne de plus ; le ratio passif sous le ratio actif (colonne « Ratios »), les ancrages sous les torons. Le tableau ne s'élargit pas, le téléphone reste lisible.
3. Total : ratio passif pondéré par la surface des dalles où il est connu des deux côtés, somme des ancrages.
4. Choix : un ratio passif à zéro d'un côté veut dire « non renseigné », pas un écart ; l'écran ne crie pas à l'écart pour un devis qui ne l'a jamais porté.
5. Choix : ces deux écarts s'affichent sans motif ni alerte, comme le ratio actif : ils expliquent. Le ratio passif n'entre toujours pas dans le prix.

## B. Validation du dépassement avant l'exécution
1. Une dalle dont le **montant HT** de pré-exécution dépasse celui du devis (règle `Hausse` existante, sans remise des deux côtés) est **« À valider »** : elle ne passe pas à l'exécution sans l'accord du **responsable administratif** ou du **chef de projet**. Choix : le directeur aussi (« tout ce qui est fait par n'importe quel utilisateur peut aussi être fait par le directeur »).
2. Choix : la validation se fait **par dalle**, avec « Valider les dépassements » pour plusieurs à la fois. Une dalle sans dépassement n'attend pas les autres. Le total du projet ne bloque pas : s'il dépasse, une dalle au moins dépasse.
3. L'accord garde qui, quand, les deux montants et un commentaire facultatif ; il s'ajoute à un historique, rien ne s'efface. Il **vaut pour ces montants** : si l'un change, un nouvel accord est demandé. L'écran envoie les montants vus ; s'ils ont changé entre-temps, refus, pour ne rien valider à l'aveugle.
4. **Ce qui est retenu** sans accord, pour tous, avec la raison :
   - « Valider les fichiers » de la dalle (c'est ce qui la transmet au bureau de dessin) ;
   - l'ouverture du **premier** dossier de plans, par les deux chemins qui créent une version ;
   - l'étape 1, réalisée ou forcée.
   Restent possibles : dépôt de fichiers, chiffrage, remarques, affectation d'un dessinateur.
5. **Reprise** (choix) : une dalle qui a déjà un dossier de plans ouvert ou l'étape 1 faite continue ; un dépassement qui apparaît ensuite est signalé et à valider, mais n'arrête pas les plans en cours. Aucun accord n'est inventé pour l'existant.
6. Sans devis validé, sans pré-exécution, ou dalle absente d'un des deux côtés : rien n'est retenu, comme aujourd'hui (choix).
7. Le **motif** existant demeure et reste facultatif : l'ingénieur explique, le responsable valide et le lit au moment de valider. Choix : une hausse reste signalée jusqu'à l'**accord** ; un motif seul ne l'éteint plus.
8. **Avis** (cloche) : dépassement à valider pour le responsable administratif, le chef de projet et le directeur, avec un lien vers l'onglet ; accord donné pour ceux qui valident les fichiers de la dalle (ingénieurs), sauf à son auteur. Jamais de montant dans un avis, un message de refus ou un écran destiné à une fonction qui ne voit pas les montants (dessinateurs, chantier).
9. **Écran** : dans « Fichiers et écarts avec le devis », la ligne dit « Plus chère que le devis : à valider » avec le bouton pour qui valide, ou « Dépassement validé par X le ... ». Pour les autres, qui doit valider. Badge en tête du panneau. Dans l'onglet Exécution, la dalle retenue dit pourquoi, sans montant, à la place du bouton qui serait refusé.

## Technique
- Le module Devis tient les accords ; le module Projets interroge une interface de `Contracts.cs` (dalles retenues d'un projet), relue au moment de l'action et non depuis un relevé ancien. Une erreur de lecture ne laisse pas passer.
- Migration nouvelle, sans toucher aux anciennes. Rôles par `Policies`, jamais en dur. `HeureMaroc` pour les dates affichées.
- Tests d'abord : unitaires (règle, accord périmé, ratio passif non renseigné, ancrages par type, ancrages doublés) et d'intégration (chaque point retenu, rôles, reprise, montants changés, absence de montant pour un dessinateur).
- Le jeu de démonstration (`scripts/donnees-demo.py`) doit encore aller au bout.
- Mettre à jour BUSINESS_RULES, DECISIONS, PROGRESS.
