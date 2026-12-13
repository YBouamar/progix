#!/bin/sh
# Déclenche une tâche récurrente Hangfire de l'environnement de test : ./lancer.sh commercial-photo-balance
# Conteneur SDK sur le réseau du projet progix-test ; chaîne de connexion lue dans l'API de test, jamais affichée.
# Ne pas utiliser sur la production sans demande explicite.
set -e
cd "$(dirname "$0")"
rm -rf api && docker cp progix-test-api-1:/app ./api >/dev/null
CS=$(docker inspect progix-test-api-1 --format '{{range .Config.Env}}{{println .}}{{end}}' | grep '^ConnectionStrings__Postgres=' | cut -d= -f2-)
docker run --rm --network progix-test_default -e CS="$CS" -v "$PWD:/src" -w /src mcr.microsoft.com/dotnet/sdk:8.0 dotnet run -- "$1"
rm -rf api bin obj
