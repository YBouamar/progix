# Messagerie entre utilisateurs

Demandée et validée par Yassine le 2026-12-24. Production (`main`) d'abord, après les 11 retours du même jour ; report sur `refonte-interface` ensuite. « Choix » : précision de Claude, à noter « À confirmer » dans BUSINESS_RULES.

## But
Une page où tous les utilisateurs de PROGIX se trouvent et discutent entre eux. Le chat de chaque projet reste dans sa fiche, séparé.

## Règles validées
- Page « Messagerie » ouverte à toutes les fonctions : tous les utilisateurs actifs, recherche, conversations récentes en haut, nombre de messages non lus.
- Conversations à deux, et groupes créés par n'importe quel utilisateur.
- Texte et fichiers joints (photos, PDF, plans). Réception en direct, bulle et cloche.
- Chacun supprime son propre message ; « Message supprimé » reste visible à sa place.
- **Seuls les participants lisent une conversation**, ni le directeur ni l'administrateur : ni liste, ni recherche, ni compteur, ni fichier, ni événement en direct, ni journal. Réponse 404 à toute autre personne, sans dire que la conversation existe.

## Choix
- Une seule conversation par paire de personnes, garantie en base (deux envois simultanés n'en créent pas deux). Elle n'existe qu'au premier message.
- Groupe : un nom obligatoire, trois personnes au moins à la création. Le créateur renomme, ajoute et retire ; chacun peut quitter. Si le créateur quitte, le plus ancien participant le remplace. Une personne ajoutée lit les messages à partir de son arrivée ; une personne partie ou retirée ne lit plus rien. Arrivées et départs s'inscrivent dans le fil.
- Texte de 4 000 caractères au plus, comme le chat de projet. Pas de modification d'un message. Un message supprimé perd son texte et ses fichiers pour tous, y compris en base.
- Compte désactivé : son historique reste lisible par l'autre, on ne peut plus lui écrire.
- Lu ou non lu : chacun voit ses propres messages non lus ; à deux, « Vu » sous le dernier message lu par l'autre.
- Un avis dans la cloche par conversation non lue, regroupé ; pas d'avis pour la conversation ouverte à l'écran. Un groupe peut être mis en sourdine.
- Pas d'appel, de message vocal, de réaction ni de courriel.

## Construction
- Module `Progix.Modules.Messagerie`, schéma `messagerie` (conversations, participants, messages), sur le modèle du module Tâches. Une règle unique de visibilité, utilisée partout. Routes `/api/conversations` (`/api/messagerie` appartient au chat de projet).
- Personnes par `IUtilisateursLookup`, fichiers par `IContexteFichiers`, événements limités par `Changement.Destinataires`.
- Messages lus par pages, du plus récent au plus ancien. Envoi protégé contre le doublon par un identifiant de l'appareil.
- Aucune conversation dans le cache hors ligne ; rien du contenu dans les journaux du serveur.
- Écran : liste à gauche et fil à droite sur ordinateur ; l'un puis l'autre sur téléphone, la zone de saisie au-dessus du clavier et de la barre du bas. Pastille du nombre de non lus dans le menu.
- Le texte est affiché comme du texte ; seules les adresses http(s) deviennent des liens. Fichier d'un type inconnu : téléchargé, jamais ouvert dans la page.

## Vérification
Confidentialité essayée route par route avec un directeur et un administrateur non participants, une personne retirée d'un groupe et un compte désactivé ; deux navigateurs qui s'écrivent en direct ; double envoi ; ordinateur et téléphone.
