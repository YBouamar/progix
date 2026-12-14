# PROGIX

Système d'information métier pour les dalles en béton précontraint par post-tension.

## Stack

| Couche | Technologie |
| --- | --- |
| Front web | Next.js (React, TypeScript), Tailwind CSS, composants de type shadcn/ui |
| API | ASP.NET Core 8 (C#), REST + OpenAPI (Swagger) |
| Architecture | Monolithe modulaire, un schéma PostgreSQL et un DbContext par module |
| Données | PostgreSQL 16, Entity Framework Core (migrations appliquées au démarrage) |
| Cache et sessions | Redis |
| Fichiers | MinIO (compatible S3) |
| Tâches planifiées | Hangfire |
| Authentification | ASP.NET Identity, jeton JWT dans un cookie HttpOnly |

## Démarrer

```bash
docker compose up --build
```

| Service | Adresse |
| --- | --- |
| Application | http://localhost:3000 |
| API (Swagger) | http://localhost:8080/swagger |
| Hangfire | http://localhost:8080/hangfire |
| MinIO (console) | http://localhost:9001 |

## Comptes de démonstration

Mot de passe commun : `Progix#2026`

| Rôle | Identifiant |
| --- | --- |
| Directeur | directeur |
| Chef de projet | chef.projet |
| Responsable administratif | responsable.administratif |
| Administrateur | administrateur |
| Ingénieur en chef | ingenieur.chef |
| Ingénieur | ingenieur |
| Dessinateur en chef | dessinateur.chef |
| Dessinateur | dessinateur |
| Responsable logistique | responsable.logistique |
| Responsable chantier | responsable.chantier |
| Chef de chantier | chef.chantier |
| Chef de région | chef.region |
| Technicien | technicien |
| Responsable production | responsable.production |
| Responsable qualité | responsable.qualite |
| Magasinier | magasinier |
| Gestionnaire de stock | gestionnaire.stock |
| Responsable achats | responsable.achats |
| Responsable ventes directes | responsable.ventes.directes |
| Technico-commercial | technico.commercial |
| Directeur commercial | directeur.commercial |
| Manager commercial | manager.commercial |
| Comptabilité client | comptabilite.client |
| Secrétariat commercial | secretariat.commercial |

Comptes ajoutés par `scripts/donnees-demo.py` (voir plus bas), en plus de ceux créés par le serveur avec `Seed__DemoUsers` (un par fonction) :

| Rôle | Identifiant |
| --- | --- |
| Technicien | ayoub.mrani |
| Technicien | soufiane.kabbaj |
| Chef de région | adil.benjelloun |
| Chef de chantier | mounir.alaoui |
| Administrateur limité à BECOMAR | admin.becomar |
| Directeur commercial | nabil.fassi |
| Manager commercial | hind.alami |
| Technico-commercial limité à BECOMAR | omar.bennani |
| Technico-commercial limité à BECOMAR | karim.lahlou |
| Technico-commercial limité à Africa PT | salma.rami |
| Comptabilité client (saisie du code client) | khadija.senhaji |
| Secrétariat commercial limité à BECOMAR | meryem.bouzid |

Pour essayer l'activité commerciale : `nabil.fassi` voit tout le module (équipe, objectifs, CA, plafonds) ; `hind.alami` valide les ouvertures de compte ;
`omar.bennani` et `karim.lahlou` (BECOMAR) ou `salma.rami` (Africa PT) ont leur portefeuille de prospects, clients et affaires, limité à leur société ;
`khadija.senhaji` saisit les codes client ; `responsable.qualite` traite les réclamations ; `directeur` tranche les plafonds de crédit.

Demandes de devis (version 10 du catalogue des droits, 2026-12-14) : `salma.rami` crée une demande (Commercial › Activité commerciale ›
Demandes de devis, ou « Demander un devis » sur une affaire) ; `chef.projet` la valide ou l'annule (Projets › Demandes de devis) et règle le seuil
d'alerte (Paramétrage › Projets et devis). Droits : « Demandes de devis : création et suivi » (`com_demandes_devis`, technico-commercial, directeur
et manager commerciaux, secrétariat ; consultation pour le chef de projet) et « Valider ou annuler une demande de devis » (`demandes_devis_decision`,
chef de projet ; le directeur a tout).

## Données fictives

Une fois PROGIX démarré, cette commande remplit la base de données inventées :

```
docker compose --profile demo run --rm demo
```

Elle crée 10 clients, 10 partenaires, 12 comptes de plus, 10 projets à tous les stades (du devis en brouillon au projet terminé), leurs dalles et leur suivi de chantier,
les devis, contrats, bons de livraison, factures, règlements, avoirs, dépenses, bordereaux et attestations, ainsi que le stock.
Elle remplit aussi l'activité commerciale, pour en essayer toutes les fonctions : équipe par région avec initiales, listes et services de réclamation,
concurrents ; une trentaine de prospects de sources variées (dont un import au format de l'application des salons, avec doublons) ;
des prospects qualifiés, un devenu client avec son ouverture de compte terminée et d'autres en cours (revue, validation, refus) ;
des demandes de plafond de crédit (accordées, en attente d'avis, favorable) ; 23 affaires dans tous les statuts (accrochées à un projet de post-tension
avec devis validé, concrétisées par une vente directe livrée, ratées avec motif et concurrent, accrochées sans pièce) avec comptes rendus, prochaines actions
et livraisons prévues ; trois demandes de devis (deux en attente, une validée avec son projet et son devis brouillon) ; objectifs par commercial et par société, prévisions de CA et import du CA historique ; des réclamations à chaque étape
dont une hors délai ; des retours impayés régularisés ou non, côté projets comme côté vente directe ; des clients rattachés aux commerciaux
(balance âgée et carnet de commandes remplis).
Tout passe par l'API, avec les comptes de démonstration : les règles métier et les numérotations s'appliquent comme à l'écran.
La commande s'ajoute aux données existantes et peut être relancée : chaque partie vérifie d'abord ce qui existe déjà.
Seule la réclamation hors délai a besoin d'un accès direct à la base, car l'API ne permet pas de fixer une échéance passée :
sans la variable `DEMO_PSQL` (connexion psql, par exemple `DEMO_PSQL=postgresql://progix:progix@postgres:5432/progix docker compose --profile demo run --rm demo` ; `psql` est alors installé dans le conteneur), le script l'ignore et le signale.
Les documents portent des dates étalées sur cinq mois ; les étapes de chantier, elles, sont horodatées au moment de l'exécution.

## Tableaux d'analyse (Metabase, facultatif)

```
docker compose --profile analyse up -d
```

Metabase s'ouvre sur http://localhost:3001. Au premier lancement, créer le compte administrateur Metabase puis ajouter la base PROGIX :
type PostgreSQL, hôte `postgres`, port `5432`, base `progix`, utilisateur `progix`, mot de passe de `POSTGRES_PASSWORD`.
Chaque module a son schéma (identity, partenaires, projets, devis, fichiers, facturation). Pour la production, préférer un utilisateur PostgreSQL en lecture seule.

## Tablette et hors ligne

PROGIX s'installe sur tablette comme une application : dans Chrome ou Safari, menu puis « Ajouter à l'écran d'accueil ».
L'installation et le mode hors ligne demandent une adresse en HTTPS (ou `localhost`).

Sans réseau, les écrans déjà ouverts restent consultables, avec leurs dernières données connues, et un bandeau le signale.
Les saisies, validations et signatures demandent le réseau : rien n'est mis en attente. Les PDF et les fichiers joints ne sont pas gardés hors ligne.
À la déconnexion, les données gardées sur l'appareil sont effacées.

## Mise en production

L'installation sur un serveur (HTTPS, secrets, sauvegardes, mises à jour) est décrite dans [DEPLOIEMENT.md](DEPLOIEMENT.md).
Elle utilise `docker-compose.prod.yml`, distinct du fichier de développement.

## Organisation

```
backend/src/Progix.Api                    Hôte : charge les modules, Swagger, Hangfire, Redis
backend/src/Progix.SharedKernel           Contrat IModule, rôles, politiques
backend/src/Modules/Progix.Modules.*      Un module métier = Domain, Application, Infrastructure, Endpoints
web/src/app                               Écrans Next.js
```

Pour repartir d'une base vide : `docker compose down -v`.
