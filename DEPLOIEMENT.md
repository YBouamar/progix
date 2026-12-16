# Déployer PROGIX sur un serveur (VPS)

Ce guide installe PROGIX sur un VPS sous Ubuntu ou Debian, avec HTTPS automatique.
Compter 30 à 45 minutes. Les commandes se tapent dans un terminal.

## Ce qu'il faut avant de commencer

- Le VPS : son adresse IP et le mot de passe `root` (dans l'espace client de l'hébergeur). 8 Go de mémoire conseillés, 4 Go au minimum.
- Un nom de domaine ou un sous-domaine, par exemple `progix.votre-domaine.ma`. Sans domaine, pas de HTTPS : à éviter pour un usage réel.

## 1. Faire pointer le domaine vers le serveur

Chez le gestionnaire de votre domaine, créer un enregistrement DNS :

| Type | Nom | Valeur |
|---|---|---|
| A | progix | l'adresse IP du VPS |

La prise en compte demande de quelques minutes à quelques heures. Vérification : `ping progix.votre-domaine.ma` doit répondre avec l'IP du VPS.

## 2. Préparer le serveur

Se connecter :

```
ssh root@ADRESSE_IP
```

Mettre à jour, installer Docker et le pare-feu :

```
apt update && apt upgrade -y
curl -fsSL https://get.docker.com | sh
apt install -y ufw rsync
ufw allow OpenSSH
ufw allow 80/tcp
ufw allow 443/tcp
ufw --force enable
```

Seuls SSH (22), HTTP (80) et HTTPS (443) restent ouverts.

## 3. Copier PROGIX sur le serveur

Depuis votre ordinateur (pas depuis le serveur), dans un nouveau terminal :

```
cd ~/projects/progix
rsync -az --delete \
  --exclude node_modules --exclude .next --exclude bin --exclude obj \
  --exclude _to_delete --exclude .env \
  ./ root@ADRESSE_IP:/opt/progix/
```

La même commande sert ensuite à envoyer chaque nouvelle version. Le fichier `.env` du serveur n'est jamais écrasé.

## 4. Régler les secrets

Sur le serveur :

```
cd /opt/progix
cp deploiement/env.production.exemple .env
nano .env
```

À remplir :

- `SITE_ADDRESS` et `PUBLIC_URL` : votre domaine.
- `POSTGRES_PASSWORD`, `MINIO_ROOT_PASSWORD`, `JWT_KEY` : trois valeurs différentes, générées chacune avec `openssl rand -hex 32`.
- `ADMIN_EMAIL` et `ADMIN_PASSWORD` : le premier compte directeur.

Puis protéger le fichier : `chmod 600 .env`.

Attention : `POSTGRES_PASSWORD` et `MINIO_ROOT_PASSWORD` sont fixés au premier démarrage. Les changer ensuite dans `.env` ne change pas ceux de la base et du stockage.

## 5. Démarrer

```
cd /opt/progix
docker compose -f docker-compose.prod.yml --env-file .env up -d --build
```

La première construction prend 5 à 10 minutes. Suivre le démarrage :

```
docker compose -f docker-compose.prod.yml ps
docker compose -f docker-compose.prod.yml logs -f api
```

Ouvrir ensuite `https://progix.votre-domaine.ma` et se connecter avec l'identifiant `directeur` et le mot de passe choisi.

## 6. Premiers réglages dans PROGIX

1. Paramétrage, Entités : identité légale et logo de chaque société.
2. Paramétrage, Utilisateurs : créer les comptes de l'équipe. Aucun compte de démonstration n'existe en production.
3. Vérifier un PDF (un devis signé, par exemple) et le dépôt d'un fichier.

### Courriels aux directeurs

PROGIX envoie un courriel à chaque compte « Directeur » actif après une réception de dalle, une mise en tension, une injection, et à chaque nouveau paiement saisi.
Pour l'activer, remplir les lignes `SMTP_...` du fichier `.env` avec les réglages d'envoi de votre messagerie (hôte, port, identifiant, mot de passe, adresse d'expédition), puis relancer :

```
docker compose -f docker-compose.prod.yml --env-file .env up -d
```

Un échec d'envoi ne bloque jamais l'étape ni le paiement : le courriel est retenté plusieurs fois, et le motif apparaît dans `logs api`.
Vérifiez l'adresse e-mail du compte directeur dans Paramétrage, Utilisateurs : c'est elle qui reçoit les messages.

## 7. Sauvegardes

Tester une sauvegarde à la main :

```
cd /opt/progix && ./deploiement/sauvegarde.sh
```

La programmer chaque nuit à 2 h :

```
(crontab -l 2>/dev/null; echo "0 2 * * * /opt/progix/deploiement/sauvegarde.sh >> /var/log/progix-sauvegarde.log 2>&1") | crontab -
```

Les archives sont gardées 14 jours dans `/root/sauvegardes-progix`. Elles sont sur le même serveur : rapatriez-les régulièrement ailleurs, par exemple depuis votre ordinateur :

```
rsync -az root@ADRESSE_IP:/root/sauvegardes-progix/ ~/sauvegardes-progix/
```

### Restaurer

```
cd /opt/progix
C="docker compose -f docker-compose.prod.yml --env-file .env"
$C stop api web-test
$C exec -T postgres pg_restore -U progix -d progix --clean --if-exists < /root/sauvegardes-progix/progix-base-DATE.dump
docker run --rm -v progix_miniodata:/data -v /root/sauvegardes-progix:/sauvegarde alpine \
  sh -c "rm -rf /data/* && tar xzf /sauvegarde/progix-fichiers-DATE.tar.gz -C /data"
$C up -d
```

## 8. Mettre à jour PROGIX

1. Sur le serveur : `./deploiement/sauvegarde.sh`.
2. Depuis votre ordinateur : la commande `rsync` de l'étape 3.
3. Sur le serveur : `docker compose -f docker-compose.prod.yml --env-file .env up -d --build`.

Les évolutions de la base s'appliquent toutes seules au démarrage.

## Environnement de test (progixx)

Installé le 2026-12-12 sur le même VPS que la production : https://progixx.bacybrains.com. Il fait essayer la branche `refonte-interface` par le métier sans toucher à la production (toujours au commit `4a459d0`, branche `main`).

- Pile Docker séparée, projet « progix-test », dans `/opt/apps/progix-test` : clone git de la branche `refonte-interface`, fichier `docker-compose.test.yml`, secrets dans `.env.test` (non suivi, généré sur le serveur).
- Le web rejoint le réseau Docker de la production (`progix_default`, alias `progix-test-web`). Le service s'appelle `web-test` et ne doit jamais s'appeler `web` : Docker ajoute le nom du service comme alias sur chaque réseau, et un alias `web` sur `progix_default` fait répartir le Caddy de la production entre les deux sites (incident du 2026-12-16). Pour reconstruire le web de test : `up -d --build --no-deps web-test`. Le Caddy de la production a un bloc `progixx.bacybrains.com` (Caddyfile du serveur modifié sur place ; copie de l'ancien sous `deploiement/Caddyfile.avant-progixx.*`).
- Une sauvegarde de la base de production a été faite avant l'installation, dans `/opt/apps/progix/backups/`.
- Aucun SMTP n'est configuré (test comme production) : aucun courriel ne part.

Mettre à jour le test :

```
cd /opt/apps/progix-test && git pull --ff-only && docker compose -f docker-compose.test.yml --env-file .env.test up -d --build
```

Données de démonstration (déjà lancées avec succès le 2026-12-12 : 30 comptes, 20 fonctions, 16 projets sur les 7 activités) :

```
docker compose -f docker-compose.test.yml --env-file .env.test --profile demo run --rm demo
```

Elles passent par l'adresse publique, car en Production le cookie de session est `Secure`.

**Activité commerciale** (déployée le 2026-12-14, commit `4999776`). Avant la mise à jour, sauvegarder la base de test :

```
cd /opt/apps/progix-test && docker exec progix-test-postgres-1 pg_dump -U progix -d progix -Fc > sauvegarde-avant-commercial-$(date +%Y%m%d-%H%M).dump
```

Au démarrage, l'API applique les migrations (schéma `commercial`, retour impayé du négoce), passe le catalogue des droits en version 9 (comptes agent commercial devenus technico-commerciaux, fonction retirée) et crée les comptes des cinq fonctions commerciales. `/api/health` liste alors `Commercial`.

Les données commerciales (équipe, prospects, crédit, affaires, réclamations, impayés, objectifs et CA) viennent du même script ; il se relance sans risque et complète ce qui manque. La réclamation hors délai a besoin de `DEMO_PSQL` (connexion psql à la base, par le réseau du projet) : le service installe alors `postgresql-client`. La construire sur le serveur depuis `.env.test`, sans jamais l'afficher ni l'écrire dans un fichier suivi :

```
cd /opt/apps/progix-test
PW=$(grep -E '^POSTGRES_PASSWORD=' .env.test | cut -d= -f2-)
DEMO_PSQL="host=postgres port=5432 user=progix dbname=progix password='$PW'" \
  docker compose -f docker-compose.test.yml --env-file .env.test -p progix-test --profile demo run --rm -T -e DEMO_PSQL demo
```

Le script dure plusieurs minutes : par SSH, le lancer en arrière-plan (`setsid nohup ... > /tmp/progix-test-demo.log 2>&1 < /dev/null &`) et lire la fin du journal (récapitulatif « Activité commerciale », dont « 1 hors délai » pour les réclamations). Une copie de ces commandes est sur le serveur : `/opt/apps/progix-test/.demo-commercial.sh` (non suivie).

**Déclencher une tâche récurrente tout de suite** (par exemple `commercial-photo-balance`, photo de la balance âgée prévue le lundi à 5 h UTC, nécessaire au cas F19 du cahier de recette). Le tableau de bord Hangfire n'existe qu'en développement, et avancer la date dans les tables `hangfire` ne suffit pas (Hangfire recalcule la prochaine exécution depuis la règle cron). L'outil `scripts/declencher-tache` appelle `RecurringJobManager.TriggerJob`, comme le bouton « Déclencher » du tableau de bord, sans changer le calendrier :

```
cd /opt/apps/progix-test && sh scripts/declencher-tache/lancer.sh commercial-photo-balance
```

Il copie `/app` de l'API de test (pour lire le type de la tâche), lit la chaîne de connexion dans le conteneur sans l'afficher, compile et lance l'outil dans un conteneur `mcr.microsoft.com/dotnet/sdk:8.0` sur le réseau `progix-test_default`, puis nettoie. Vérifier ensuite `GET /api/commercial/recouvrement/photos` (date du jour en UTC). Si l'outil s'arrête en erreur, un verrou `hangfire:lock:recurring-job:<tâche>` peut rester dans `hangfire.lock` : il expire seul après 10 minutes. Fait le 2026-12-13 à 23 h 45 UTC : photo du 2026-12-13, 18 lignes.

Mot de passe de tous les comptes de test : la valeur de `ADMIN_PASSWORD` dans `.env.test` (`grep ADMIN_PASSWORD /opt/apps/progix-test/.env.test`). Ne jamais l'écrire dans un fichier suivi. Liste des comptes : README.

## Ce qui change par rapport à votre poste

- HTTPS partout, certificat obtenu et renouvelé automatiquement.
- Base de données, stockage et API fermés à Internet : seul le site est exposé.
- Pas de comptes de démonstration, pas de documentation d'API publique.
- Cinq mots de passe faux de suite bloquent un compte quelques minutes.

## En cas de souci

| Symptôme | À regarder |
|---|---|
| Le site ne répond pas | `docker compose -f docker-compose.prod.yml ps` puis `logs caddy` |
| « Certificat » en erreur | Le DNS ne pointe pas encore vers le serveur, ou les ports 80 et 443 sont fermés |
| Connexion refusée après identifiant correct | `PUBLIC_URL` doit commencer par `https://` et correspondre au domaine |
| Erreur à l'ouverture d'un PDF ou d'un fichier | `logs api` |
