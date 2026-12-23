# Report sur la refonte : planning, import Word, lien client

Approuvé par Yassine le 2026-12-23 : reporter les trois fonctions sur `refonte-interface`, avec les demandes de devis intégrées au planning. Les règles des deux autres conceptions du même jour s'appliquent ; ce document ne dit que ce qui change.

Source : commits `312ff22` à `2910e47` de `main`.

## Demandes de devis dans le planning (une seule liste)
Approches : une seule liste alimentée par les deux origines (**retenue**) ; deux écrans séparés, écarté : le chef de projet devrait surveiller les deux.

1. Une demande de devis enregistrée par un commercial apparaît aussitôt dans le planning, sans ressaisie, avec la mention « Demande de devis » et son code. Le formulaire des commerciaux ne change pas.
2. **En attente**, elle est « À affecter ». Elle se décide sur son écran (validation ou annulation), ouvert depuis le planning : l'affectation, « Commencer », « Transformer en projet » et « Annuler » directs du planning ne s'y appliquent pas, et l'API les refuse avec un message qui y renvoie.
3. À la **validation**, le chef de projet fixe aussi la date limite d'envoi (facultative, « À confirmer »). Le projet, les affectations et le devis brouillon se créent comme aujourd'hui ; la ligne du planning reçoit le projet, l'ingénieur du devis, la date, et passe En cours.
4. À l'**annulation**, la ligne du planning est annulée avec le même motif.
5. Ensuite elle suit les règles communes : date limite modifiable par qui affecte, alertes orange et rouge, « Envoyée » à l'envoi du devis.
6. Les informations propres à la demande de devis se modifient sur son écran ; le planning les relit. Les plans gardent leur circuit actuel (copie vers le projet) : aucun fichier en double.
7. Reprise au démarrage, sans doublon, des demandes de devis **en attente**. Les demandes déjà décidées ne sont pas reprises (« À confirmer »).
8. Une ligne au plus par demande de devis (index unique). Une validation interrompue puis reprise ne crée ni second projet ni seconde ligne.
9. L'avis existant « demande de devis en retard de décision » reste ; pas de second avis pour le même fait.
10. Modules : Commercial et Projets communiquent par `Contracts.cs` seulement.

## Adaptations
- Droits : catalogue `Droits.cs` (nouvelle version), avec des actions pour voir le planning, y écrire, affecter et fixer la date, et pour les informations client si aucun droit existant ne convient ; mêmes fonctions qu'en production au départ. Aucun `IsInRole`.
- Comptes limités à une société : `FiltreEntite`, `VoitEntite`, `RefusEntite`. Une demande **sans société** est visible des seuls comptes non limités, de ses ingénieurs affectés, de son auteur et de son commercial. Une demande créée par un compte limité prend sa société.
- Activités : la transformation demande l'activité du projet comme la création ordinaire. La règle « envoi du devis » vaut pour toutes les activités.
- Clients : fiche commerciale et prospects existent ici ; une réception par lien écrit la fiche du partenaire, sans créer de prospect. Un doublon se cherche comme à la création d'un partenaire.
- Menu horizontal et style de la refonte ; cloche selon sa structure ici.
- Migrations régénérées sur l'instantané de la refonte, sans copier celles de `main`.
