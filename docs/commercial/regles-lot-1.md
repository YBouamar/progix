# Lot 1 : Partenaires et Projets (règles et constats)

Activité commerciale, palier 1. Contrats implémentés : `IPartenairesEcriture`, `IPartenairesLookup.CoordonneesAsync` et `ClientsAsync` (module Partenaires), `IProjetsLookup.ClientsDesProjetsAsync` et `IProjetsStatut.DefinirCommercialAsync` (module Projets). Type « Maître d'ouvrage » (décision D12).

## Règles codées

**Doublons, une seule règle** (`Partenaires/Application/DoublonsPartenaires.cs`), utilisée par la fiche (`/api/partenaires/doublon`, `/doublons-probables`, création et modification), l'import Excel et le contrat `IPartenairesEcriture.DoublonsAsync` :

- ICE (sans espaces) ou CIN (sans espaces, en majuscules) identique : **bloquant**.
- Même nom (minuscules, sans accents ni ponctuation, 3 caractères au moins) ou même téléphone (9 derniers chiffres) : **probable**, avertissement. Cinq au plus, les plus anciennes fiches d'abord.
- Les fiches archivées comptent. Un partenaire bloquant n'est pas répété parmi les probables.
- Motif du contrat : `ice`, `cin`, `nom` ou `telephone` (le nom l'emporte quand nom et téléphone concordent) ; l'écran garde ses libellés (« même nom et même téléphone »...).
- **Correction** : pour une personne physique, le nom se compare désormais sans la civilité et dans les deux ordres (« prénom nom » et « nom prénom »). Avant, l'écran envoyait « prénom nom » et le serveur comparait à « M. prénom nom » : une personne physique déjà enregistrée n'était jamais signalée pendant la saisie. L'import comparait avec la civilité des deux côtés ; il suit maintenant la même règle.

**Création depuis l'activité commerciale** (`Partenaires/Infrastructure/PartenairesEcriture.cs`) :

- Mêmes contrôles que la fiche (`PartenairesEndpoints.Valider` : type connu, raison sociale, ICE de 15 chiffres, courriel), plus les longueurs des colonnes (refus propre au lieu d'une erreur de base).
- Doublon bloquant : refus, avec le message de l'écran (« Un client ou partenaire existe déjà avec cet identifiant : X. ») et la liste des doublons, aucun identifiant. Doublon probable sans `malgreDoublonsProbables` : refus avec les doublons ; avec, création.
- Les identifiants contrôlés sont ceux enregistrés : un ICE n'est gardé que pour une personne morale, une CIN que pour une personne physique.
- **Personne physique** : `NouveauPartenaire.Nom` s'écrit « prénom nom » ; le premier mot devient le prénom, le reste le nom de famille. Un seul mot : refus « indiquez le prénom puis le nom ». Civilité laissée vide (on ne la devine pas), nationalité « Marocaine » comme à l'import. **À savoir pour le lot 5** (rattachement d'un prospect personne physique).
- Pas d'exonération de TVA à la création ; le type est celui transmis (« client final » par défaut côté lot 5).
- Création simultanée du même ICE ou de la même CIN : l'index unique tranche, le résultat renvoie le doublon.
- Le paramètre `par` est journalisé (le partenaire n'a pas de colonne d'auteur).

**Compléter une coordonnée** (`CompleterCoordonneesAsync`) : un téléphone ou un courriel ne s'écrit que s'il est vide sur la fiche. Une coordonnée déjà renseignée est refusée **sans comparaison**, même si la valeur proposée est identique (sinon le refus confirmerait une valeur à qui ne la voit pas). Tout ou rien : si l'une des deux est refusée, rien n'est écrit. Fiche « société du groupe » : refus (ses coordonnées suivent le Paramétrage). Courriel sans « @ » ou rien à compléter : refus.

**Ajouter un contact** : nom obligatoire, courriel avec « @ », longueurs des colonnes ; permis aussi sur la fiche d'une société du groupe (ses contacts se modifient déjà sur sa fiche).

**Coordonnées** (`CoordonneesAsync`) : téléphone, courriel et contacts (ordre de création), sans masquage : le module Commercial masque lui-même.

**Liste des clients** (`ClientsAsync`, BUSINESS_RULES 14) : types « Client final » et « Entreprise de construction », plus tout client d'un projet non supprimé ; non archivés ; fiche « société du groupe » exclue (D18). Texte cherché dans raison sociale, nom, prénom et ville. Page de 1 à 100 lignes. `ClientResume.Type` est le code du type (`client_final`...), pas son libellé.

**Clients des projets** (`ClientsDesProjetsAsync`) : clients distincts des projets non supprimés.

**Commercial aligné sur l'affaire** (`DefinirCommercialAsync`, D2) : agit à chaque appel. Refus : projet introuvable, projet supprimé, personne qui n'est pas un utilisateur actif de qualité commercial (même contrôle que la fiche projet). Le commercial déjà en place reste accepté, même devenu inactif. Le nom enregistré est celui du compte (le nom transmis ne sert que si le compte n'en a pas). Marque le commercial du projet comme choisi (`CommercialRepris`), pour que la reprise depuis les devis ne s'applique plus.

**Type « Maître d'ouvrage »** (D12) : code `maitre_ouvrage`, pour un partenaire qui n'est que cela. Non exclusif : tout partenaire peut être maître d'ouvrage. Il ne fait pas d'un partenaire un client (pas de situation financière) sauf s'il est client d'un projet. Il apparaît d'office dans les onglets de la liste des partenaires et dans le choix du type (liste servie par `/api/partenaires/compteurs`), dans la trame d'import (type reconnu, ligne ajoutée à l'onglet « Aide ») et dans `web/src/app/(app)/clients/types.ts` (`TYPE_MAITRE_OUVRAGE`, `TYPES_CLIENT`).

## Constats et points pour le coordinateur

- `web/src/app/(app)/clients/page.tsx` garde sa propre constante `TYPES_CLIENT` ; `types.ts` en porte désormais une copie exportée. À remplacer par l'import lors d'un prochain passage sur `page.tsx` (hors de ma liste).
- `PartenairesLookup` reçoit `IProjetsLookup` (lecture des clients des projets) ; `ProjetsLookup` reçoit `IUtilisateursLookup`. Aucun cycle d'injection (vérifié par les tests d'intégration, qui démarrent l'API complète).
- Aucune migration : le type est une valeur de colonne existante (30 caractères).
