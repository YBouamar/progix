using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Endpoints;

/// <param name="Action">« creer », « existante » (la fiche choisie est gardée telle quelle) ou « ignorer ».</param>
public record FicheImportee(string Action, Guid? PartenaireId, PartenaireInput? Fiche);
public record ImportWordInput(FicheImportee Client, List<FicheImportee>? Partenaires);

/// <summary>
/// Import d'un client depuis la fiche de renseignement ou le contrat Word (décidé le 2026-12-23). La lecture n'écrit rien et ne garde pas le
/// fichier ; l'enregistrement crée le client et ses partenaires en une fois, après contrôle à l'écran.
/// </summary>
public static class ImportWord
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/partenaires/import-word").WithTags("Clients et partenaires").RequireAuthorization(Policies.Commercial);

        g.MapPost("/", async (IFormFile fichier) =>
        {
            if (fichier.Length > TexteWord.TailleMax) return Conflit("Le fichier dépasse 5 Mo.");
            if (!fichier.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)) return Conflit("Déposez un document Word (.docx).");
            using var flux = new MemoryStream();
            await fichier.CopyToAsync(flux);
            DocumentLu? lu;
            try { lu = LecteurFicheWord.Lire(flux.ToArray()); }
            catch (DocumentWordException e) { return Conflit(e.Message); }
            return lu is null
                ? Conflit("Document non reconnu : déposez une fiche de renseignement client ou un contrat de personne physique. Rien n'a été créé.")
                : Results.Ok(new
                {
                    lu.Document, lu.Projet, lu.Client, lu.Signalements,
                    partenaires = lu.Partenaires.Select(p => new { p.Type, typeLabel = TypesPartenaire.Labels[p.Type], p.Nom, p.Adresse, p.Telephone, p.Email, p.Signalements }),
                });
        }).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(TexteWord.TailleMax + 65536));

        g.MapPost("/enregistrer", async (ImportWordInput input, PartenairesDbContext db) =>
        {
            var fiches = new List<(string Cle, FicheImportee F)> { ("client", input.Client) };
            fiches.AddRange((input.Partenaires ?? []).Select((p, i) => ($"partenaires.{i}", p)));
            if (fiches.Count > 21) return Conflit("Trop de partenaires dans une seule fiche.");

            var erreurs = new Dictionary<string, string[]>();
            foreach (var (cle, f) in fiches)
            {
                if (f.Action is not ("creer" or "existante" or "ignorer")) erreurs[$"{cle}.action"] = ["Choix inconnu."];
                else if (f.Action == "existante" && !await db.Partenaires.AnyAsync(p => p.Id == f.PartenaireId && !p.Supprime)) erreurs[$"{cle}.action"] = ["Choisissez la fiche existante."];
                else if (f.Action == "creer")
                    foreach (var (champ, messages) in f.Fiche is null ? new() { ["action"] = ["Fiche absente."] } : PartenairesEndpoints.Valider(f.Fiche)) erreurs[$"{cle}.{champ}"] = messages;
            }
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);

            var identifiants = new HashSet<string>();
            var crees = new List<Partenaire>();
            foreach (var (_, f) in fiches.Where(x => x.F.Action == "creer"))
            {
                var p = new Partenaire { Provenance = Provenances.ImportWord };
                // L'exonération de TVA et les contacts ne viennent pas de ces documents.
                PartenairesEndpoints.Appliquer(p, f.Fiche! with { ExonereTva = false, Contacts = null });
                if (await PartenairesEndpoints.TrouverDoublon(db, p.Ice, p.Cin, null) is { } d)
                    return Results.Conflict(new { message = $"Un client ou partenaire existe déjà avec cet identifiant : {PartenairesEndpoints.Citer(d)}. Utilisez sa fiche.", id = d.Id });
                if ((p.Ice ?? p.Cin) is { } identifiant && !identifiants.Add(identifiant)) return Conflit($"L'identifiant {identifiant} figure deux fois dans cette saisie.");
                crees.Add(p);
            }
            if (crees.Count == 0) return Conflit("Rien à créer : toutes les fiches sont existantes ou ignorées.");
            db.Partenaires.AddRange(crees);
            // Un seul enregistrement, donc une seule transaction : tout est créé, ou rien.
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (PartenairesEndpoints.IdentifiantPris(e)) { return Conflit("Un client ou partenaire vient d'être créé avec cet identifiant : rechargez la liste."); }
            return Results.Ok(new { clientId = input.Client.Action == "creer" ? crees[0].Id : input.Client.Action == "existante" ? input.Client.PartenaireId : null, crees = crees.Count });
        });
    }

    private static IResult Conflit(string message) => Results.Conflict(new { message });
}
