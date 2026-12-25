using Microsoft.Extensions.Logging;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record DalleInput(string? Bloc, string? Immeuble, int Niveau, string? Detail, decimal Surface);
public record DoublerAncragesInput(bool Doubler);
public record DallesParNiveauxInput(string? Bloc, string? Immeuble, List<int>? Niveaux);
public record NiveauParamInput(int? Valeur, string? Libelle, bool Actif);
public record NiveauxParamInput(List<NiveauParamInput>? Niveaux);

public static class DallesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        // Niveaux des dalles : liste ordonnée et libellés, réglés dans le Paramétrage, et à la création d'une dalle, par qui a l'écriture sur le module « Niveaux des dalles ».
        var param = app.MapGroup("/api/parametres/niveaux").WithTags("Paramétrage").RequireAuthorization();
        param.MapGet("/", async (ProjetsDbContext db, ClaimsPrincipal user) => Results.Ok(await NiveauxParam(db, user)));
        param.MapPut("/", async (NiveauxParamInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.Niveaux, Droits.Modification)) return Results.Forbid();
            var liste = (input.Niveaux ?? []).Select(n => n with { Libelle = n.Libelle?.Trim() }).ToList();
            if (liste.Any(n => string.IsNullOrEmpty(n.Libelle))) return ProjetsEndpoints.Conflit("Chaque niveau a un libellé.");
            if (liste.Any(n => n.Libelle!.Length > 60)) return ProjetsEndpoints.Conflit("Un libellé de niveau compte au plus 60 caractères.");
            if (liste.GroupBy(n => n.Libelle!.ToUpperInvariant()).FirstOrDefault(x => x.Count() > 1) is { } double_)
                return ProjetsEndpoints.Conflit($"Le niveau « {double_.First().Libelle} » figure deux fois.");
            if (!liste.Any(n => n.Actif)) return ProjetsEndpoints.Conflit("Au moins un niveau doit rester proposé.");
            var existants = await db.Niveaux.ToListAsync();
            if (liste.Any(n => n.Valeur is int v && existants.All(e => e.Valeur != v))) return ProjetsEndpoints.Conflit("Un niveau de la liste n'existe plus : rechargez la page.");
            // Un niveau porté par une dalle ne se supprime pas : il se désactive, pour que la dalle garde son libellé.
            var retires = existants.Where(e => liste.All(n => n.Valeur != e.Valeur)).ToList();
            var valeursRetirees = retires.Select(r => r.Valeur).ToList();
            var utilises = await db.Dalles.Where(d => valeursRetirees.Contains(d.Niveau)).GroupBy(d => d.Niveau).Select(x => new { x.Key, Nb = x.Count() }).ToListAsync();
            if (utilises.FirstOrDefault() is { } u)
                return ProjetsEndpoints.Conflit($"Le niveau « {retires.First(r => r.Valeur == u.Key).Libelle} » est porté par {u.Nb} dalle(s) : décochez « Proposé » au lieu de le supprimer.");
            db.Niveaux.RemoveRange(retires);
            // Un nouveau niveau reçoit une valeur jamais utilisée ; sa place dans la liste vient de son rang.
            var suivante = existants.Select(e => e.Valeur).Append(0).Max() + 1;
            for (var i = 0; i < liste.Count; i++)
            {
                var n = existants.FirstOrDefault(e => e.Valeur == liste[i].Valeur);
                if (n is null) db.Niveaux.Add(n = new NiveauDalle { Valeur = suivante++ });
                n.Libelle = liste[i].Libelle!;
                n.Actif = liste[i].Actif;
                n.Ordre = i;
                n.UpdatedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync();
            NiveauxDalle.Charger(await db.Niveaux.AsNoTracking().ToListAsync());
            return Results.Ok(await NiveauxParam(db, user));
        });

        var g = app.MapGroup("/api/projets/{id:guid}/dalles").WithTags("Dalles").RequireAuthorization().AvecControleEcarts();

        g.MapGet("/", async (Guid id, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            var dalles = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync();
            var niveaux = await db.Niveaux.AsNoTracking().OrderBy(n => n.Ordre).ToListAsync();
            return Results.Ok(new
            {
                // Niveaux proposés, plus ceux qui ne le sont plus mais que portent encore des dalles du projet.
                niveaux = niveaux.Where(n => n.Actif || dalles.Any(d => d.Niveau == n.Valeur))
                    .Select(n => new { valeur = n.Valeur, label = n.Actif ? n.Libelle : $"{n.Libelle} (n'est plus proposé)", actif = n.Actif }),
                dalles = dalles.Select(d => Dto(d, projet.Code)),
                peutImporterAdapt = !projet.Supprime && user.Peut(Droits.Adapt),
            });
        });

        g.MapPost("/", async (Guid id, DalleInput input, ProjetsDbContext db) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var erreurs = await Valider(input, db, null);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);

            await using var tx = await db.Database.BeginTransactionAsync();
            var d = new Dalle { ProjetId = id, Numero = await db.NumeroSuivantAsync($"dalle:{id:N}") };
            Appliquer(d, input);
            db.Dalles.Add(d);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(Dto(d, projet.Code));
        }).Exige(Droits.Dalles, Droits.Modification);

        g.MapPut("/{did:guid}", async (Guid id, Guid did, DalleInput input, ProjetsDbContext db, IDevisLookup devis) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id);
            if (projet is null || d is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var erreurs = await Valider(input, db, d.Niveau);
            // Toute modification de surface d'une dalle chiffrée dans un devis envoyé ou validé impose une nouvelle version de ce devis.
            if (!erreurs.ContainsKey("surface") && Math.Round(input.Surface, 2) != d.Surface
                && await devis.DevisSurAutreSurfaceAsync(d.Id, Math.Round(input.Surface, 2)) is { } engage)
                erreurs["surface"] = [$"La surface est chiffrée dans le devis {engage} : créez d'abord une nouvelle version de ce devis, puis modifiez la surface."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            Appliquer(d, input);
            d.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(d, projet.Code));
        }).Exige(Droits.Dalles, Droits.Modification);

        // Case « Doubler les ancrages » (décidé le 2026-12-17) : réglée dalle par dalle par qui modifie les dalles ou saisit la commande usine.
        // Elle change les ancrages proposés ensuite (lecture ADAPT, plans de câblage, import de tendons), jamais un devis émis ni une commande enregistrée.
        g.MapPut("/{did:guid}/doubler-ancrages", async (Guid id, Guid did, DoublerAncragesInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.Dalles, Droits.Modification) && !user.Peut(Droits.CommandeSaisie)) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id);
            if (projet is null || d is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (projet.Activite != Activites.PostTension) return ProjetsEndpoints.Conflit("Les ancrages ne concernent que la post-tension.");
            d.DoublerAncrages = input.Doubler;
            d.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(d, projet.Code));
        });

        // Suppression d'une dalle créée par erreur : seulement si rien n'en dépend (chantier, étude, devis, facturation).
        // Ses remarques ne la retiennent pas : elles partent avec elle (décidé le 2026-12-22).
        // Ses remarques ne la retiennent pas : elles partent avec elle (décidé le 2026-12-22).
        // La numérotation du projet ne revient pas en arrière : le numéro supprimé n'est pas réattribué.
        g.MapDelete("/{did:guid}", async (Guid id, Guid did, ProjetsDbContext db, IEnumerable<IUsagesDalle> usages, ILoggerFactory logs, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id, ct);
            if (projet is null || d is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (projet.Bloque) return ProjetsEndpoints.Conflit("Ce projet est bloqué : ses dalles ne se modifient plus.");
            var ref_ = $"{projet.Code}-{d.Suffixe}";
            var motif = SuppressionDalle.Refus(d) ?? await MotifDependance(db, did, ct);
            // Zone d'un projet hors post-tension : elle ne se supprime plus dès qu'une étape de son activité est faite.
            if (motif is null && await db.EtapesZone.AnyAsync(l => l.DalleId == did && l.FaitLe != null, ct)) motif = "une étape de son activité est déjà faite";
            if (motif is null && await db.LotsZone.AnyAsync(l => l.DalleId == did, ct)) motif = "des lots de production lui sont rattachés";
            if (motif is null)
                foreach (var u in usages)
                    if (await u.UsageAsync(did, ct) is { } m) { motif = m; break; }
            if (motif is not null) return ProjetsEndpoints.Conflit(SuppressionDalle.Message(d.Citer(projet.Code), motif));
            foreach (var u in usages) await u.RetirerAsync(did, user.Identity?.Name ?? "", ct);
            db.EtapesZone.RemoveRange(db.EtapesZone.Where(l => l.DalleId == did));
            db.BesoinsZone.RemoveRange(db.BesoinsZone.Where(l => l.DalleId == did));
            db.Dalles.Remove(d);
            await db.SaveChangesAsync(ct);
            logs.CreateLogger("Dalles").LogInformation("Dalle {Reference} supprimée par {Utilisateur}", ref_, user.Identity?.Name);
            return Results.NoContent();
        }).Exige(Droits.Dalles, Droits.Suppression);

        // Création des dalles d'un coup : une dalle par niveau coché, dans l'ordre de la liste des niveaux, surface à renseigner.
        g.MapPost("/niveaux", async (Guid id, DallesParNiveauxInput input, ProjetsDbContext db) =>
        {
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            var coches = (input.Niveaux ?? []).Distinct().ToList();
            if (coches.Count == 0) return ProjetsEndpoints.Conflit("Cochez au moins un niveau.");
            var niveaux = await db.Niveaux.AsNoTracking().Where(n => n.Actif && coches.Contains(n.Valeur)).OrderBy(n => n.Ordre).ToListAsync();
            if (niveaux.Count != coches.Count) return ProjetsEndpoints.Conflit("Un niveau coché est inconnu ou n'est plus proposé : rechargez la page.");

            await using var tx = await db.Database.BeginTransactionAsync();
            var crees = new List<Dalle>();
            foreach (var n in niveaux)
            {
                var d = new Dalle { ProjetId = id, Numero = await db.NumeroSuivantAsync($"dalle:{id:N}") };
                Appliquer(d, new DalleInput(input.Bloc, input.Immeuble, n.Valeur, null, 0));
                db.Dalles.Add(d);
                crees.Add(d);
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(crees.Select(d => Dto(d, projet.Code)));
        }).Exige(Droits.Dalles, Droits.Modification);

        // Import des deux exports ADAPT de la dalle (PTTotal et RebarTotal) : ratios, types d'ancrage, ancrages et gaines.
        g.MapPost("/{did:guid}/adapt", async (Guid id, Guid did, HttpRequest req, ProjetsDbContext db, IDevisLookup devis, IFichiersContenu depot, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!user.Peut(Droits.Adapt)) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == did && x.ProjetId == id);
            if (projet is null || d is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (!req.HasFormContentType) return ProjetsEndpoints.Conflit("Déposez les deux exports ADAPT de la dalle.");
            var fichiers = (await req.ReadFormAsync()).Files;
            if (fichiers.Count != 2) return ProjetsEndpoints.Conflit("Déposez les deux exports ADAPT de la dalle : PTTotal et RebarTotal.");
            if (fichiers.Any(f => f.Length is 0 or > TailleMaxAdapt)) return ProjetsEndpoints.Conflit("Chaque export ADAPT pèse au plus 5 Mo.");
            var contenus = new List<string>();
            var octets = new List<byte[]>();
            foreach (var f in fichiers)
            {
                var (brut, texte) = await LireAsync(f);
                if (!texte.StartsWith(@"{\rtf")) return ProjetsEndpoints.Conflit($"{f.FileName} n'est pas un export RTF d'ADAPT (fichier .rtf ou .rtf.doc).");
                contenus.Add(texte); octets.Add(brut);
            }
            var r = LectureAdapt.Analyser(contenus[0], contenus[1]);
            if (r.Donnees is not { } a) return ProjetsEndpoints.Conflit(r.Erreur!);

            var avertissements = LectureAdapt.Avertissements(contenus[0], contenus[1], a, d.Surface);
            // Une dalle sans surface prend celle du plancher ADAPT ; sinon sa surface est conservée et l'écart signalé.
            if (d.Surface == 0)
            {
                var surface = LectureAdapt.SurfaceReprise(a.SurfacePlancher);
                if (await devis.DevisSurAutreSurfaceAsync(d.Id, surface) is { } engage)
                    return ProjetsEndpoints.Conflit($"La surface est chiffrée dans le devis {engage} : créez d'abord une nouvelle version de ce devis.");
                d.Surface = surface;
                avertissements.Add("La surface de la dalle est reprise du plancher ADAPT, arrondie au m².");
            }
            var pt = LectureAdapt.Lire(contenus[0]).Genre == LectureAdapt.Genre.Precontrainte ? 0 : 1;
            a.FichierPt = Nom(fichiers[pt].FileName);
            a.FichierRebar = Nom(fichiers[1 - pt].FileName);
            // Les fichiers d'origine sont conservés avec la dalle.
            a.FichierPtId = (await depot.DeposerAsync(AdaptDalle.Contexte, d.Id, AdaptDalle.CategoriePt, a.FichierPt, "application/rtf", new MemoryStream(octets[pt]), user, ct)).Id;
            a.FichierRebarId = (await depot.DeposerAsync(AdaptDalle.Contexte, d.Id, AdaptDalle.CategorieRebar, a.FichierRebar, "application/rtf", new MemoryStream(octets[1 - pt]), user, ct)).Id;
            a.ImporteLe = DateTime.UtcNow;
            a.ImportePar = user.UserName();
            d.Adapt = a;
            d.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { dalle = Dto(d, projet.Code), avertissements });
        }).DisableAntiforgery();

        // Dépôt groupé des exports ADAPT de plusieurs dalles (fiche du devis) : chaque fichier est reconnu (PTTotal ou RebarTotal),
        // lu, puis rattaché à la dalle désignée, ou à celle que sa surface désigne sans doute possible. Sinon il attend qu'on choisisse sa dalle.
        // Champs du formulaire : « fichiers » ; « dalles », un identifiant ou vide par fichier, dans le même ordre ;
        // « candidates », les dalles entre lesquelles deviner (celles du devis), toutes celles du projet par défaut ;
        // « phase » = pre_execution : les exports vont dans la pré-exécution de la dalle, sans toucher à ceux du devis.
        g.MapPost("/adapt", async (Guid id, HttpRequest req, ProjetsDbContext db, IDevisLookup devis, IEtatPreExecution etatPre, IFichiersContenu depot, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!user.Peut(Droits.Adapt)) return Results.Forbid();
            var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (projet is null) return Results.NotFound();
            if (projet.Supprime) return ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.");
            if (!req.HasFormContentType) return ProjetsEndpoints.Conflit("Déposez les exports ADAPT : PTTotal et RebarTotal.");
            var form = await req.ReadFormAsync();
            var preExecution = form["phase"] == AdaptDalle.PhasePreExecution;
            // Pré-exécution validée : figée jusqu'à sa réouverture, refus avant toute lecture ou tout envoi au stockage (décidé le 2026-12-17).
            if (preExecution && await etatPre.EstValideeAsync(id, ct))
                return ProjetsEndpoints.Conflit("La pré-exécution est validée : rouvrez-la pour déposer de nouveaux exports ADAPT.");
            AdaptDalle? Jeu(Dalle x) => preExecution ? x.AdaptPreExecution : x.Adapt;
            if (form.Files.Count is 0 or > MaxFichiersAdapt) return ProjetsEndpoints.Conflit($"Déposez entre 1 et {MaxFichiersAdapt} exports ADAPT à la fois.");
            var dalles = await db.Dalles.Where(x => x.ProjetId == id).OrderBy(x => x.Numero).ToListAsync();
            // Un même fichier peut être rattaché à plusieurs dalles (étages courants au même modèle) : identifiants séparés par des virgules.
            var designees = form["dalles"].Select(v => (v ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList()).ToList();
            var restreintes = form["candidates"].Select(v => Guid.TryParse(v, out var x) ? x : Guid.Empty).ToHashSet();
            var possibles = restreintes.Count == 0 ? dalles : dalles.Where(x => restreintes.Contains(x.Id)).ToList();

            // Lecture de tous les fichiers, puis rattachement : les PTTotal d'abord, pour qu'un RebarTotal du même dépôt retrouve la dalle par la surface du plancher.
            var lus = new List<(int Rang, IFormFile Fichier, byte[] Octets, LectureAdapt.Fichier Lu, List<Guid> Dalles)>();
            for (var i = 0; i < form.Files.Count; i++)
            {
                var f = form.Files[i];
                if (f.Length is 0 or > TailleMaxAdapt) { lus.Add((i, f, [], new(LectureAdapt.Genre.Inconnu, 0, 0, null, [], "Chaque export ADAPT pèse au plus 5 Mo."), [])); continue; }
                var (brut, texte) = await LireAsync(f);
                lus.Add((i, f, brut, LectureAdapt.AnalyserUn(texte), i < designees.Count ? designees[i] : []));
            }

            var resultats = new object?[lus.Count];
            var recus = new HashSet<(Guid, LectureAdapt.Genre)>();
            var touchees = new HashSet<Guid>();
            object Resultat(IFormFile f, LectureAdapt.Fichier lu, string etat, Dalle? d, string? message, Guid? proposee = null, List<string>? avertissements = null) => new
            {
                nom = Nom(f.FileName), genre = lu.Genre == LectureAdapt.Genre.Precontrainte ? "pt" : lu.Genre == LectureAdapt.Genre.Armatures ? "rebar" : null,
                etat, dalleId = d?.Id, reference = d is null ? null : $"{projet.Code}-{d.Suffixe}", emplacement = d?.Emplacement, message, surface = lu.Surface, ratio = lu.Ratio, proposee,
                avertissements = avertissements ?? [],
            };
            RapprochementAdapt.Candidat Candidat(Dalle x) => new(x.Id, x.Surface, Jeu(x)?.SurfacePlancher, Jeu(x)?.AvecPt == true, Jeu(x)?.AvecRebar == true);

            // Rattache un fichier lu à une dalle : surface, reprise des valeurs, dépôt du fichier. Refus : le message ; sinon les avertissements.
            async Task<(bool Ok, string? Refus, List<string> Avertissements)> Rattacher(Dalle d, byte[] octets, IFormFile f, LectureAdapt.Fichier lu)
            {
                var avertissements = LectureAdapt.Avertissements(lu, Jeu(d), d.Surface, preExecution);
                // Une dalle sans surface prend celle du plancher ADAPT ; sinon sa surface est conservée et l'écart signalé.
                // Un export de pré-exécution ne touche jamais la dalle : sa surface va dans la ligne de pré-exécution (2026-12-22).
                if (d.Surface == 0 && !preExecution)
                {
                    var surface = LectureAdapt.SurfaceReprise(lu.Surface);
                    if (await devis.DevisSurAutreSurfaceAsync(d.Id, surface) is { } engage)
                        return (false, $"La surface est chiffrée dans le devis {engage} : créez d'abord une nouvelle version de ce devis.", []);
                    d.Surface = surface;
                    avertissements.Add("La surface de la dalle est reprise du plancher ADAPT, arrondie au m².");
                }
                var nom = Nom(f.FileName);
                var a = LectureAdapt.Reporter(Jeu(d), lu, nom);
                var pt = lu.Genre == LectureAdapt.Genre.Precontrainte;
                var categorie = preExecution ? (pt ? AdaptDalle.CategoriePtPreExecution : AdaptDalle.CategorieRebarPreExecution) : pt ? AdaptDalle.CategoriePt : AdaptDalle.CategorieRebar;
                var garde = await depot.DeposerAsync(AdaptDalle.Contexte, d.Id, categorie, nom, "application/rtf", new MemoryStream(octets), user, ct);
                if (pt) a.FichierPtId = garde.Id; else a.FichierRebarId = garde.Id;
                a.ImporteLe = DateTime.UtcNow;
                a.ImportePar = user.UserName();
                if (preExecution) d.AdaptPreExecution = a; else d.Adapt = a;
                d.UpdatedAt = DateTime.UtcNow;
                recus.Add((d.Id, lu.Genre));
                touchees.Add(d.Id);
                return (true, null, avertissements);
            }

            foreach (var (rang, f, octets, lu, designees_) in lus.OrderBy(x => x.Lu.Genre == LectureAdapt.Genre.Precontrainte ? 0 : 1).ThenBy(x => x.Rang))
            {
                if (lu.Erreur is not null) { resultats[rang] = Resultat(f, lu, "refuse", null, lu.Erreur); continue; }
                var cibles = new List<Dalle>();
                if (designees_.Count > 0)
                {
                    foreach (var choisie in designees_.Distinct())
                        if (dalles.FirstOrDefault(x => x.Id == choisie) is { } trouvee) cibles.Add(trouvee);
                    if (cibles.Count == 0) { resultats[rang] = Resultat(f, lu, "refuse", null, "Dalle introuvable dans ce projet."); continue; }
                }
                else
                {
                    var sure = RapprochementAdapt.Deviner(lu.Surface, possibles.Select(Candidat).ToList());
                    var d = sure is null ? null : possibles.First(x => x.Id == sure);
                    // Deux fichiers du même genre pour la même dalle dans un seul dépôt : le second attend, on ne devine pas lequel est le bon.
                    if (d is null || recus.Contains((d.Id, lu.Genre)))
                    {
                        resultats[rang] = Resultat(f, lu, "attente", null, $"{lu.Nom} lu ({lu.Surface.ToString("N2", Fr)} m² de plancher) : choisissez sa dalle.",
                            RapprochementAdapt.Proposer(lu.Surface, lu.Genre, possibles.Select(Candidat).ToList()));
                        continue;
                    }
                    cibles.Add(d);
                }

                // Une ou plusieurs dalles : un refus sur l'une n'empêche pas les autres, il est signalé en avertissement.
                var rattachees = new List<Dalle>(); var notes = new List<string>(); string? premierRefus = null;
                foreach (var d in cibles)
                {
                    var (ok, refus, avert) = await Rattacher(d, octets, f, lu);
                    var ref_ = d.Citer(projet.Code);
                    if (ok) { rattachees.Add(d); notes.AddRange(cibles.Count > 1 ? avert.Select(m => $"{ref_} : {m}") : avert); }
                    else { premierRefus ??= refus; if (cibles.Count > 1) notes.Add($"{ref_} : {refus}"); }
                }
                if (rattachees.Count == 0) { resultats[rang] = Resultat(f, lu, "refuse", cibles[0], premierRefus); continue; }
                var res = Resultat(f, lu, "rattache", rattachees[0], null, null, notes);
                resultats[rang] = rattachees.Count == 1 ? res : new
                {
                    nom = Nom(f.FileName), genre = lu.Genre == LectureAdapt.Genre.Precontrainte ? "pt" : lu.Genre == LectureAdapt.Genre.Armatures ? "rebar" : null,
                    etat = "rattache", dalleId = rattachees[0].Id, reference = string.Join(", ", rattachees.Select(x => $"{projet.Code}-{x.Suffixe}")), emplacement = (string?)null, message = (string?)null,
                    surface = lu.Surface, ratio = lu.Ratio, proposee = (Guid?)null, avertissements = notes,
                };
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { fichiers = resultats, dalles = dalles.Where(x => touchees.Contains(x.Id)).Select(x => Dto(x, projet.Code)) });
        }).DisableAntiforgery();
    }

    private static readonly System.Globalization.CultureInfo Fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
    private const int MaxFichiersAdapt = 40;

    /// <summary>Contenu d'un export : ses octets, gardés tels quels, et son texte (les exports ADAPT sont en Latin-1).</summary>
    private static async Task<(byte[] Octets, string Texte)> LireAsync(IFormFile f)
    {
        using var tampon = new MemoryStream();
        await f.CopyToAsync(tampon);
        var octets = tampon.ToArray();
        return (octets, System.Text.Encoding.Latin1.GetString(octets));
    }

    private const long TailleMaxAdapt = 5 * 1024 * 1024;


    private static string Nom(string f) { var n = Path.GetFileName(f); return n.Length > 200 ? n[..200] : n; }

    /// <param name="niveauActuel">Niveau déjà porté par la dalle : il reste accepté même s'il n'est plus proposé.</param>
    private static async Task<Dictionary<string, string[]>> Valider(DalleInput i, ProjetsDbContext db, int? niveauActuel)
    {
        var e = new Dictionary<string, string[]>();
        // Surface laissée vide (0) : elle se renseigne plus tard, à la main ou par l'import ADAPT.
        if (i.Surface < 0) e["surface"] = ["La surface ne peut pas être négative."];
        if (i.Niveau != niveauActuel && !await db.Niveaux.AnyAsync(n => n.Valeur == i.Niveau && n.Actif)) e["niveau"] = ["Niveau inconnu ou plus proposé."];
        return e;
    }

    /// <summary>Travail déjà rattaché à la dalle dans ce module (plans, rapports, commande, fiches, mesures) : null si aucun.</summary>
    private static async Task<string?> MotifDependance(ProjetsDbContext db, Guid did, CancellationToken ct)
    {
        if (await db.VersionsPlans.AnyAsync(x => x.DalleId == did, ct)) return "des plans y sont déposés";
        if (await db.EnvoisBct.AnyAsync(x => x.DalleId == did, ct)) return "ses plans ont été envoyés au bureau de contrôle";
        if (await db.RapportsEcrasement.AnyAsync(x => x.DalleId == did, ct)) return "un rapport d'écrasement y est rattaché";
        if (await db.CommandesUsine.AnyAsync(x => x.DalleId == did, ct)) return "une commande usine existe";
        if (await db.FichesInjection.AnyAsync(x => x.DalleId == did, ct)) return "une fiche d'injection existe";
        if (await db.FichesAutoControle.AnyAsync(x => x.DalleId == did, ct)) return "une fiche d'auto-contrôle existe";
        if (await db.FichesTension.AnyAsync(x => x.DalleId == did, ct) || await db.MesuresTension.AnyAsync(x => x.DalleId == did, ct)) return "des mesures de tension existent";
        if (await db.EtapeTraces.AnyAsync(x => x.DalleId == did, ct)) return "l'historique du chantier n'est pas vide";
        if (await db.AffectationsEtude.AnyAsync(x => x.DalleId == did, ct) || await db.AffectationsExecution.AnyAsync(x => x.DalleId == did, ct)) return "des intervenants lui sont affectés";
        return null;
    }

    private static async Task<object> NiveauxParam(ProjetsDbContext db, ClaimsPrincipal user)
    {
        var niveaux = await db.Niveaux.AsNoTracking().OrderBy(n => n.Ordre).ToListAsync();
        var parNiveau = await db.Dalles.GroupBy(d => d.Niveau).Select(x => new { x.Key, Nb = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Nb);
        return new
        {
            modifiable = user.Peut(Droits.Niveaux, Droits.Modification),
            niveaux = niveaux.Select(n => new { valeur = n.Valeur, libelle = n.Libelle, actif = n.Actif, dalles = parNiveau.GetValueOrDefault(n.Valeur) }),
        };
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Appliquer(Dalle d, DalleInput i)
    {
        d.Bloc = Clean(i.Bloc);
        d.Immeuble = Clean(i.Immeuble);
        d.Niveau = i.Niveau;
        d.Detail = Clean(i.Detail);
        d.Surface = Math.Round(i.Surface, 2);
    }

    /// <summary>Exports ADAPT lus ; les ancrages tiennent compte de la case « Doubler les ancrages » de la dalle (2026-12-17).</summary>
    private static object? AdaptDto(AdaptDalle? a, int parTendon) => a is null ? null : new
    {
        ratioActif = a.RatioActif, ratioPassif = a.RatioPassif, surfacePlancher = LectureAdapt.SurfaceReprise(a.SurfacePlancher), surfaceLue = Math.Round(a.SurfacePlancher, 2), plancher = a.Plancher,
        fichierPt = a.FichierPt, fichierRebar = a.FichierRebar, fichierPtId = a.FichierPtId, fichierRebarId = a.FichierRebarId, importeLe = a.ImporteLe, importePar = a.ImportePar,
        systemes = a.Systemes.Select(s => new { torons = s.Torons, ancrages = s.Ancrages * parTendon, tendons = s.Cables, extremitesActives = s.ExtremitesActives, gaine = s.LongueurGaines, longueurTorons = s.LongueurTorons }),
    };

    internal static object Dto(Dalle d, string codeProjet) => new
    {
        id = d.Id, reference = $"{codeProjet}-{d.Suffixe}", numero = d.Numero, version = d.Version.ToString(),
        produit = Dalle.Produit, bloc = d.Bloc, immeuble = d.Immeuble,
        niveau = d.Niveau, niveauLabel = Dalle.NiveauLabel(d.Niveau), emplacement = d.Emplacement, detail = d.Detail, surface = d.Surface,
        dessinateurId = d.DessinateurId, dessinateur = d.DessinateurNom,
        etapesFaites = d.EtapesFaites,
        adapt = AdaptDto(d.Adapt, d.AncragesParTendon), adaptPreExecution = AdaptDto(d.AdaptPreExecution, d.AncragesParTendon), doublerAncrages = d.DoublerAncrages,
        etape = d.EtapesFaites >= Etapes.Total ? "Réalisée" : d.EtapesFaites == 0 ? "Non commencée" : $"{d.EtapesFaites + 1} · {Etapes.Get(d.EtapesFaites + 1).Label}",
    };
}
