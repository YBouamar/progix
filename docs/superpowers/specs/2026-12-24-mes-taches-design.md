# Mes tâches : conception et plan

Approuvé par Yassine le 2026-12-24 : proposition retenue, avec la règle « un utilisateur peut voir ses tâches, les tâches qu'il a créées pour d'autres personnes, ou les tâches sur lesquelles il est tagué ». Production (`main`) d'abord, report sur `refonte-interface` ensuite.

## But
Donner à chaque utilisateur une page pour noter, confier et suivre ses tâches, au lieu de consignes orales ou par messagerie qui se perdent.

Hors périmètre : tâches répétitives, fichiers joints, courriels, onglet dans la fiche du projet, vue de la direction sur les tâches des autres.

## Approches
- **Visibilité limitée aux personnes concernées, retenue** : chacun note librement.
- Le directeur et le chef de projet voient tout : écarté par la réponse de Yassine.
- Ajouter les tâches au Planning des demandes : écarté, il suit l'envoi des devis et n'est pas ouvert à toutes les fonctions.

## Règles
1. **Tâche** : titre obligatoire (200 car.). Facultatifs : description, projet, échéance (jour, avec heure facultative), priorité (basse, normale par défaut, haute), responsable (un seul, soi-même par défaut), acteurs secondaires (plusieurs).
2. **Accès à la page** : toutes les fonctions, sans module d'habilitation. Compte actif et connecté.
3. **Visibilité** : créateur, responsable, acteurs secondaires. **Personne d'autre, directeur et administrateur compris** : c'est une exception voulue à « le directeur peut tout faire ». Une tâche non visible répond 404, partout (détail, gestes, commentaires, avis, filtres, compteurs, temps réel). Une personne retirée d'une tâche ne la voit plus, sauf si elle l'a créée.
4. **États** : en attente, en cours, réalisée, annulée. Créateur et responsable : modifier, réassigner, annuler (motif facultatif), rouvrir, tout changement d'état. Acteur secondaire : voir, commenter, passer en cours ou réalisée ; il ne modifie pas, ne réassigne pas, n'annule pas. Aucune suppression physique : on annule. Une tâche réalisée ou annulée se rouvre (retour à en attente) avant d'être modifiée.
5. **Tag** : parmi les utilisateurs actifs, toutes fonctions. Une personne désactivée reste affichée sur ses tâches, n'est plus proposée. Le responsable n'est pas aussi acteur secondaire. La liste proposée ne donne que le nom et la fonction.
6. **Projet** : on ne lie qu'un projet que l'on peut consulter. Une personne taguée sans accès au projet voit son code et son libellé, sans lien. Projet supprimé ensuite : la tâche reste, avec la mention.
7. **Commentaires** : par toute personne concernée, dans l'ordre, sans modification ni suppression.
8. **Échéance** au jour du Maroc (`HeureMaroc`). En retard : jour passé, ou heure passée le jour même si une heure est donnée. « Proche » : aujourd'hui ou demain. Jamais d'alerte sur une tâche réalisée ou annulée. Une échéance déjà passée à la saisie avertit sans refuser.
9. **Avis dans la cloche**, jamais pour ses propres actions : être désigné responsable ; être ajouté comme acteur secondaire ; échéance proche, puis dépassée (responsable et acteurs ; le créateur seulement s'il en est) ; tâche confiée réalisée ou annulée (créateur) ; nouveau commentaire (les autres personnes concernées). Un avis de tag disparaît une fois la tâche ouverte. Il se renouvelle si la personne est retirée puis remise. L'avis ouvre la tâche.
10. Une seule tâche par double clic ou nouvel essai réseau ; modification concurrente refusée avec un message clair.

## Écran `/taches`
Menu « Mes tâches », groupe Suivi, juste après le tableau de bord, avec le nombre de tâches en retard ou du jour ; raccourci dans la barre du bas sur téléphone, sans chasser l'accès principal de la fonction.
- Bascule **Aujourd'hui | Liste | Calendrier** (choix gardé par appareil, et dans l'adresse). « Nouvelle tâche » partout, et saisie rapide au titre (Entrée) dans Aujourd'hui, avec l'échéance du jour.
- **Aujourd'hui** : en retard, aujourd'hui, en cours sans échéance ; « Terminées aujourd'hui » repliées. Case à cocher pour réaliser, avec « Annuler » pendant quelques secondes. Seulement les tâches dont on est responsable ou acteur.
- **Liste** : portée (mes tâches, confiées à d'autres, où je participe, toutes), état (terminées masquées par défaut), projet, échéance (en retard, aujourd'hui, 7 jours, sans date, période), priorité, recherche ; tri par échéance ; pagination ; cartes sur téléphone.
- **Calendrier** : mois et semaine, sur le modèle de l'agenda du Planning, à réutiliser plutôt qu'à recopier. Un clic sur un jour prépare une tâche à cette date. Les demandes du Planning dont on est ingénieur s'y ajoutent dans une autre couleur avec leur libellé, en lecture seule, un clic les ouvre dans le Planning ; seulement pour qui a ce module. Liste de jours sur téléphone.
- Détail dans un panneau, adresse `/taches?tache=<id>`. États, priorités et retards se lisent en texte, jamais par la couleur seule.

## Technique
- Module neuf `Progix.Modules.Taches`, schéma `taches` : `taches`, `taches_acteurs`, `taches_commentaires`, `taches_lectures` ; index sur responsable, créateur, acteur et échéance ; `Version` de concurrence ; clé de création du client unique par créateur. Première migration du module.
- Autres modules par `Contracts.cs` seulement (utilisateurs actifs, projets). Le calendrier lit le Planning par son API existante, depuis l'écran.
- Domaine pur et testé : transitions, droits par rôle dans la tâche, `Alerte`, visibilité (une seule expression partagée par toutes les lectures).
- Temps réel : une modification ne prévient que les personnes concernées ; vérifier que le flux d'événements ne diffuse à personne d'autre un titre ou un identifiant exploitable.
- Hors ligne : la page ne laisse pas les tâches d'une personne visibles à la suivante sur le même appareil (règle de cache existante).

## Étapes, tests d'abord, un commit chacune
1. Domaine, module, migration.
2. API, visibilité, droits. Un test par rôle dans la tâche et par geste, directeur non concerné compris.
3. Avis de la cloche et temps réel.
4. Écrans, essai dans un navigateur à 1440 et 390 px.
5. Documentation (BUSINESS_RULES, DECISIONS, PROGRESS, PROJECT, ARCHITECTURE).
