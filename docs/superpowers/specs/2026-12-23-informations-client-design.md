# Informations client : import Word et lien de saisie. Conception et plan

Approuvé par Yassine le 2026-12-23 : proposition retenue, avec « enregistrement direct avec contrôle » (option A). Production (`main`) d'abord, report sur `refonte-interface` ensuite.

## But
Ne plus ressaisir un client : importer le document Word reçu, ou envoyer un lien au client, qui remplit ses informations et celles de ses partenaires sans compte PROGIX. Le lien ne doit donner aucun accès à PROGIX.

Hors périmètre : scans, photos, PDF, anciens `.doc`, dépôt de fichiers par le client, envoi du lien par PROGIX (la personne le copie), création d'un projet.

## Approches pour la réception
- **A, retenue** : la fiche est créée tout de suite, marquée « À vérifier ». Rapide, avec un contrôle visible ensuite.
- B : rien avant validation. Plus strict, une étape de plus à chaque fois.
- Donner un compte invité au client : écarté, il ouvrirait une session dans PROGIX.

## 1. Import Word
1. Bouton « Importer une fiche Word » dans Clients et partenaires, pour qui peut créer un client.
2. Deux documents reconnus à leur contenu, pas à leur nom :
   - **fiche de renseignement** : tableau « Raison Sociale | Adresse | N° Registre de commerce | N° ICE » (libellés en tête de colonne, valeurs dans les lignes dessous, réunies si elles tiennent sur plusieurs lignes) ; tableau « Bureau d'études techniques, Bureau de contrôle, Architecte, Laboratoire » par « Adresse | Tel | Email », où le nom du partenaire est écrit dans la première cellule, sous le libellé, ou à la place d'une valeur ; titre du projet, seulement montré ;
   - **contrat personne physique** : la phrase « Mr NOM de nationalité X, né le JJ-MM-AAAA, à LIEU demeurant à ADRESSE titulaire de CIN°XXXX » et la liste de la maîtrise d'œuvre (nom, puis « Tel: »). Civilités Mr, M., Mme, Mlle ; né ou née ; dates avec tirets, barres ou points. Le nom complet est découpé en prénom et nom, signalé « à vérifier » : l'ordre n'est pas certain.
   La société du groupe (« Le Fournisseur ») ne doit jamais être prise pour le client.
3. Lecture tolérante : accents, casse, espaces insécables, apostrophes courbes. Un champ illisible reste vide et se signale ; jamais de valeur devinée. Un document non reconnu le dit, sans rien créer.
4. L'analyse n'écrit rien. Écran de contrôle modifiable : le client, puis chaque partenaire (« Créer », « Utiliser la fiche existante », « Ignorer »). Doublons : ICE ou CIN bloquant ; nom ou téléphone, avertissement, fiche existante proposée. Tout s'enregistre dans une seule transaction.
5. Fichier : `.docx` de 5 Mo au plus. Archive contrôlée (taille décompressée et nombre d'entrées limités), aucune entité XML externe, aucune macro ni lien suivi, rien n'est conservé.

## 2. Lien de saisie
1. « Demander les informations » : pour un nouveau client (repère interne obligatoire, par exemple « Villa Exemple », jamais montré au client) ou une fiche existante. Le lien complet n'est montré qu'une fois, avec « Copier » et un message prêt à coller. Perdu : on en crée un autre.
2. Validité **7 jours**, **un seul envoi**. États : en attente, rempli, expiré, annulé. Suivi : créé par, le, expire le, rempli le. Annulation possible tant qu'il est en attente. Un nouveau lien pour la même fiche annule le précédent.
3. Page publique `/informations` : société ou particulier ; coordonnées, identifiants (IF compris) ; bureau d'études, bureau de contrôle, architecte, laboratoire, facultatifs. Sobre, utilisable au téléphone, sans menu ni donnée de PROGIX. Mention de l'usage des données. Écran de fin « Vos informations ont été transmises ».
4. **Réception**, en une transaction :
   - nouveau client : fiche créée, « À vérifier », type Client final ;
   - fiche existante : seuls les champs vides sont remplis ; les différences sont gardées comme propositions à accepter ou refuser une par une ; rien n'est écrasé ;
   - ICE ou CIN déjà connu ailleurs : aucune fiche créée ni modifiée, la réception est gardée « Doublon à traiter » et une personne la rattache ou l'écarte. **Le client voit le même écran de fin** ;
   - partenaires : créés « À vérifier », ou rattachés comme propositions si le nom ou le téléphone est connu ;
   - les champs sensibles d'un client (exonération de TVA, attestation, archive, type) ne viennent jamais du formulaire.
5. « À vérifier » : pastille dans la liste et sur la fiche, filtre, bouton « Marquer vérifié » (qui, quand). Avis dans la cloche pour la personne qui a créé le lien, le chef de projet et le directeur.
6. Droits internes : ceux de la modification d'un client (politique et module Clients).

## 3. Sécurité du lien (exigences, chacune testée)
1. Jeton de 32 octets aléatoires (`RandomNumberGenerator`), en base64url. En base : son empreinte SHA-256 seulement, index unique.
2. Le jeton est dans le **fragment** de l'adresse (`/informations#jeton`) : il n'est donc envoyé ni dans les journaux du serveur, ni dans le `Referer`. La page le lit, le retire de la barre d'adresse et l'envoie dans le **corps** d'un POST. Jamais écrit dans un journal ni dans un message d'erreur.
3. Deux points d'accès anonymes seulement, sous `/api/public/informations` : `ouvrir` (répond valable ou non, et la date d'expiration, **rien d'autre**) et `envoyer`. Ils ignorent toute session, n'en créent pas et n'émettent aucun cookie.
4. Inconnu, expiré, annulé, déjà utilisé : **même réponse**, même code, sans dire lequel.
5. Usage unique garanti sous verrou : deux envois simultanés ne créent qu'une fiche.
6. Limites : par adresse IP et globale, sur les deux points d'accès ; corps de 64 Ko au plus ; refus 429. L'adresse IP vient de l'en-tête du proxy seulement si l'appel vient du réseau interne ; à défaut, la limite globale protège.
7. Liste fermée de champs : un champ inconnu est refusé. Longueurs, formats (ICE 15 chiffres, e-mail, date), caractères de contrôle retirés. Texte brut partout, échappé dans les écrans, les PDF et les exports Excel (une valeur commençant par `=`, `+`, `-` ou `@` n'y devient pas une formule).
8. En-têtes de la page : `Content-Security-Policy` stricte compatible avec Next.js, `frame-ancestors 'none'`, `Referrer-Policy: no-referrer`, `X-Content-Type-Options: nosniff`, `Cache-Control: no-store`, `X-Robots-Tag: noindex, nofollow`. Pas de service worker qui garderait la page ou les saisies.
9. Aucune ressource extérieure. Un appel d'une autre origine est refusé (`Origin` vérifié).
10. Journal : création, ouverture refusée, envoi, annulation, sans donnée personnelle ni jeton. Données d'un lien écarté ou d'une réception traitée : effacées de la réception après 30 jours (tâche Hangfire).

## Technique
- Module Partenaires, son schéma : `demandes_informations` (empreinte, repère, partenaire visé, dates, état, auteur) et `receptions_informations` (contenu, propositions, traitement) ; sur `partenaires` : `AVerifier`, `VerifieLe`, `VerifiePar`, provenance. Nouvelle migration.
- Lecture Word : `DocumentFormat.OpenXml` s'il est déjà dans l'arbre des dépendances (ClosedXML l'apporte), sans nouvelle bibliothèque. Lecteur pur, testé.
- Validation et doublons : ceux de `PartenairesEndpoints`, réutilisés.
- `docker-compose.prod.yml` et `deploiement/` ne changent pas.

## Étapes, chacune avec ses tests d'abord et son commit
1. Lecteur Word. Tests avec des documents **fabriqués par le test** (données inventées) sur le modèle exact des deux documents : vides, remplis, valeurs sur plusieurs lignes, fournisseur non confondu, archive piégée, faux `.docx`.
2. Import : analyse et enregistrement, écran de contrôle.
3. Lien et réception côté serveur, avec un test par exigence de la section 3.
4. Page publique, écrans de suivi, « À vérifier », cloche.
5. Tests d'attaque sur l'application lancée, essai à l'écran (1440 et 390 px), documentation (BUSINESS_RULES, DECISIONS, PROGRESS).
