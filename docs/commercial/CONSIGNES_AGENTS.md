# Consignes communes aux agents du module commercial

Tu développes UN lot du module « Activité commerciale » de PROGIX (reprise d'Accroch'), dans une copie de travail isolée (worktree git) de la branche `refonte-interface`. D'autres agents développent d'autres lots en même temps dans leurs propres copies : la fusion se fait ensuite. Tout conflit vient d'un fichier modifié hors de ta liste.

## À lire d'abord

1. `CLAUDE.md` (règles du projet : français, aucun tiret long, conventions de module, migrations jamais modifiées).
2. `docs/PROPOSITION_COMMERCIAL.md` : ta section de lot, la section 2.4 (contrats), 3.1 (tables), 6.1 (règles des lots parallèles) et 6.2 (la liste EXACTE de tes fichiers).
3. `docs/BUSINESS_RULES.md`, section 15 « Activité commerciale », et `docs/DECISIONS.md` (décisions D1 à D20 du 2026-12-13).
4. Le code d'Accroch' à reprendre : `/home/claude/accroch` (lecture seule ; `prisma/schema.prisma`, `src/lib/`, `src/app/(app)/`). Reprends ses fonctionnalités et ses règles, pas sa pile technique ni sa charte : PROGIX garde son identité visuelle et ses composants (`web/src/components/ui/`).

## Règles

- Ne modifie QUE les fichiers de ta liste (section 6.2). Les fichiers gelés (contrats, droits, rôles, `ControleDroits.cs`, `Program.cs`, la solution, `CommercialModule.cs` et son csproj, le DbContext, les services transverses, `nav.ts`, `auth.tsx`, `layout.tsx`, `web/src/app/(app)/commercial/commun/`) ne se touchent pas. S'il te manque vraiment quelque chose dans un fichier gelé, ne le modifie pas : décris le besoin dans ton rapport.
- Pas de nouvelle migration du schéma `commercial` (réservée à Expert Bastion entre deux paliers). Un lot autorisé à créer une migration dans un autre schéma le dit dans la section 6.2.
- Écris les règles métier de ton lot dans `docs/commercial/regles-lot-N.md` (N = numéro du lot), pas dans BUSINESS_RULES.md.
- Le web d'un worktree n'a pas de `node_modules` : fais `ln -s /home/claude/progix/web/node_modules web/node_modules` à la racine de ton worktree avant tout `npm`/`npx` (et ne commite pas ce lien).
- N'arrête ni ne lance de serveur sur les ports 3000 et 8080 (ils servent à d'autres). Les tests d'intégration démarrent l'API en mémoire.

## Vérification obligatoire avant de rendre

```bash
export PATH=/opt/dotnet:$PATH DOTNET_ROOT=/opt/dotnet
dotnet build backend/Progix.sln            # 0 erreur, 0 avertissement
PROGIX_TEST_PG="Host=/tmp;Username=progix;Database=postgres" dotnet test backend/Progix.sln   # tout passe
cd web && npx tsc --noEmit && npm run lint # si tu as touché au web (le build complet se fait à la fusion)
```

Si Postgres ne répond pas : `bash /tmp/claude-0/-home-claude/7c41b727-4772-5ac0-a7b9-6c86f13cc69f/scratchpad/demarrer.sh`. Ajoute des tests (unitaires et/ou d'intégration) pour chaque règle de ton lot.

## Rendu

- Commite ton travail sur la branche de ton worktree (un ou plusieurs commits, messages en français, se terminant par `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`). Ne pousse pas.
- Rapport final court : nom de la branche, fichiers modifiés (doivent tous être dans ta liste), ce qui est fait, résultats des vérifications, besoins éventuels dans des fichiers gelés.
