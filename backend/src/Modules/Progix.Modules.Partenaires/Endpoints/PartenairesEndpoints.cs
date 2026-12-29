using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Endpoints;

public static class PartenairesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/partenaires").WithTags("Clients et partenaires").RequireAuthorization();

        g.MapGet("/", async (PartenairesDbContext db, string? type, string? q, bool? archives, bool? aVerifier, bool? supprimes, int page = 1, int pageSize = 20) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = supprimes == true ? db.Partenaires.AsNoTracking().Where(p => p.Supprime) : db.Partenaires.AsNoTracking().Where(p => !p.Supprime && p.Archive == (archives ?? false));
            if (!string.IsNullOrWhiteSpace(type)) query = query.Where(p => p.Type == type);
            if (aVerifier == true) query = query.Where(p => p.AVerifier);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                query = query.Where(p =>
                    EF.Functions.ILike(p.RaisonSociale ?? "", like) || EF.Functions.ILike(p.Nom ?? "", like) ||
                    EF.Functions.ILike(p.Prenom ?? "", like) || EF.Functions.ILike(p.Ice ?? "", like) ||
                    EF.Functions.ILike(p.Cin ?? "", like) || EF.Functions.ILike(p.Ville ?? "", like));
            }
            var total = await query.CountAsync();
            var rows = await query
                .OrderBy(p => p.RaisonSociale ?? p.Nom)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(p => new { P = p, Nb = p.Contacts.Count })
                .ToListAsync();
            var items = rows.Select(r => new PartenaireListItem(r.P.Id, r.P.Type,
                TypesPartenaire.Labels.GetValueOrDefault(r.P.Type, r.P.Type), r.P.Nature, r.P.NomAffiche,
                r.P.Nature == Natures.Physique ? r.P.Cin : r.P.Ice, r.P.Ville, r.P.Telephone, r.P.Email,
                r.P.ExonereTva, r.P.Archive, r.Nb, r.P.AVerifier,
                r.P.Supprime, r.P.SuppressionMotif, r.P.SuppressionPar, r.P.SuppressionLe)).ToList();
            return Results.Ok(new PagedResult<PartenaireListItem>(items, total, page, pageSize));
        });

        g.MapGet("/compteurs", async (PartenairesDbContext db, bool? supprimes) =>
        {
            var parType = await db.Partenaires.Where(p => supprimes == true ? p.Supprime : !p.Supprime && !p.Archive)
                .GroupBy(p => p.Type).Select(x => new { Type = x.Key, Nb = x.Count() }).ToListAsync();
            return Results.Ok(TypesPartenaire.Labels.Select(t => new
            {
                type = t.Key, label = t.Value, nb = parType.FirstOrDefault(x => x.Type == t.Key)?.Nb ?? 0,
            }));
        });

        g.MapGet("/{id:guid}", async (Guid id, PartenairesDbContext db) =>
        {
            var p = await db.Partenaires.AsNoTracking().Include(x => x.Contacts).FirstOrDefaultAsync(x => x.Id == id);
            return p is null ? Results.NotFound() : Results.Ok(ToDetail(p));
        });

        // Vérification de doublon pendant la saisie (ICE ou CIN).
        g.MapGet("/doublon", async (PartenairesDbContext db, string? ice, string? cin, Guid? sauf) =>
        {
            var existant = await TrouverDoublon(db, Clean(ice), Clean(cin), sauf);
            return Results.Ok(new { doublon = existant is not null, id = existant?.Id, nom = existant is null ? null : Citer(existant) });
        });

        // Doublons probables, toutes catégories : même nom (sans accents, casse ni ponctuation) ou même téléphone.
        // Simple avertissement : seuls l'ICE et la CIN bloquent l'enregistrement.
        g.MapGet("/doublons-probables", async (PartenairesDbContext db, string? nom, string? telephone, Guid? sauf) =>
        {
            var n = NomNormalise(nom);
            var t = Chiffres(telephone);
            if (n.Length < 3 && t.Length < 9) return Results.Ok(Array.Empty<object>());
            var tous = await db.Partenaires.AsNoTracking().Where(p => p.Id != sauf && !p.Supprime).ToListAsync();
            return Results.Ok(tous
                .Select(p => new { p, nom = n.Length >= 3 && NomNormalise(p.NomAffiche) == n, tel = t.Length >= 9 && Chiffres(p.Telephone) == t })
                .Where(x => x.nom || x.tel).Take(5)
                .Select(x => new { id = x.p.Id, nom = x.p.NomAffiche, ville = x.p.Ville, motif = x.nom && x.tel ? "même nom et même téléphone" : x.nom ? "même nom" : "même téléphone" }));
        });

        g.MapPost("/", async (PartenaireInput input, PartenairesDbContext db) =>
        {
            var erreurs = Valider(input);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            var doublon = await TrouverDoublon(db, Clean(input.Ice), Clean(input.Cin), null);
            if (doublon is not null) return Conflit(doublon);

            var p = new Partenaire();
            Appliquer(p, input);
            p.Contacts = (input.Contacts ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Nom))
                .Select(c => new Contact { Nom = c.Nom.Trim(), Fonction = Clean(c.Fonction), Telephone = Clean(c.Telephone), Email = Clean(c.Email) })
                .ToList();
            db.Partenaires.Add(p);
            await db.SaveChangesAsync();
            return Results.Created($"/api/partenaires/{p.Id}", ToDetail(p));
        }).RequireAuthorization(Policies.Commercial);

        g.MapPut("/{id:guid}", async (Guid id, PartenaireInput input, PartenairesDbContext db) =>
        {
            var p = await db.Partenaires.Include(x => x.Contacts).FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return FicheSupprimee();
            var erreurs = Valider(input);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            if (input.Version is not null && input.Version != Version(p))
                return Results.Conflict(new { message = "Cette fiche a changé depuis son ouverture (autre personne, ou informations reçues du client) : fermez-la et rouvrez-la avant de la modifier." });
            var doublon = await TrouverDoublon(db, Clean(input.Ice), Clean(input.Cin), id);
            if (doublon is not null) return Conflit(doublon);

            Appliquer(p, input);
            p.UpdatedAt = DateTime.UtcNow;
            db.Contacts.RemoveRange(p.Contacts);
            foreach (var c in (input.Contacts ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Nom)))
                db.Contacts.Add(new Contact { PartenaireId = p.Id, Nom = c.Nom.Trim(), Fonction = Clean(c.Fonction), Telephone = Clean(c.Telephone), Email = Clean(c.Email) });
            await db.SaveChangesAsync();
            var frais = await db.Partenaires.AsNoTracking().Include(x => x.Contacts).FirstAsync(x => x.Id == id);
            return Results.Ok(ToDetail(frais));
        }).RequireAuthorization(Policies.Commercial);

        g.MapPost("/{id:guid}/archive", async (Guid id, bool archive, PartenairesDbContext db) =>
        {
            var p = await db.Partenaires.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Supprime) return FicheSupprimee();
            p.Archive = archive;
            p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization(Policies.Commercial);

        // Suppression logique (décidée le 2026-12-29) : directeur, chef de projet, responsable administratif. Une fiche encore utilisée par un projet actif ne se supprime pas.
        g.MapPost("/{id:guid}/supprimer", async (Guid id, SuppressionInput input, PartenairesDbContext db, ServiceInformations service, IProjetsDuPartenaire projets, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(Policies.RolesSuppressionClient)) return Results.Forbid();
            var motif = Clean(input.Motif);
            if (motif is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["motif"] = ["Le motif est obligatoire."] });
            if (motif.Length > 500) return Results.ValidationProblem(new Dictionary<string, string[]> { ["motif"] = ["500 caractères au plus."] });
            await using var tx = await db.Database.BeginTransactionAsync();
            if (await service.VerrouillerFicheAsync(id) is not { } p) return Results.NotFound();
            if (p.Supprime) return Results.Conflict(new { message = "Cette fiche est déjà supprimée." });
            var actifs = await projets.CodesActifsAsync(id);
            if (actifs.Count > 0)
                return Results.Conflict(new { message = $"Cette fiche ne peut pas être supprimée : elle est utilisée par {(actifs.Count == 1 ? "le projet" : $"{actifs.Count} projets,")} {string.Join(", ", actifs.Take(5))}{(actifs.Count > 5 ? "..." : "")}. Changez-la dans {(actifs.Count == 1 ? "ce projet" : "ces projets")} ou supprimez-{(actifs.Count == 1 ? "le" : "les")} d'abord." });
            var (maintenant, par) = (DateTime.UtcNow, user.UserName());
            (p.Supprime, p.SuppressionMotif, p.SuppressionPar, p.SuppressionLe, p.UpdatedAt) = (true, motif, par, maintenant, maintenant);
            // Un lien de saisie encore ouvert ne doit plus rien écrire sur cette fiche.
            await db.DemandesInformations.Where(d => d.PartenaireId == id && d.Etat == EtatsLien.EnAttente)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Etat, EtatsLien.Annule).SetProperty(d => d.AnnuleLe, maintenant).SetProperty(d => d.AnnulePar, par));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        });

        g.MapPost("/{id:guid}/restaurer", async (Guid id, PartenairesDbContext db, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(Policies.RolesSuppressionClient)) return Results.Forbid();
            var p = await db.Partenaires.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (!p.Supprime) return Results.Conflict(new { message = "Cette fiche n'est pas supprimée." });
            (p.Supprime, p.SuppressionMotif, p.SuppressionPar, p.SuppressionLe, p.UpdatedAt) = (false, null, null, null, DateTime.UtcNow);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    internal const string MessageSupprimee = "Cette fiche est supprimée : restaurez-la d'abord.";
    internal static IResult FicheSupprimee() => Results.Conflict(new { message = MessageSupprimee });

    /// <summary>Nom d'une fiche dans un message de doublon : une fiche supprimée garde son ICE ou sa CIN, il faut donc dire où la retrouver.</summary>
    internal static string Citer(Partenaire p) => p.Supprime ? $"{p.NomAffiche} (fiche supprimée, à restaurer)" : p.NomAffiche;

    internal static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Nom comparable : minuscules, sans accents, lettres et chiffres seulement.</summary>
    internal static string NomNormalise(string? s) => new((s ?? "").ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
        .Where(char.IsLetterOrDigit).Where(c => c < 128).ToArray());

    /// <summary>Téléphone comparable : ses 9 derniers chiffres, pour ignorer l'indicatif (+212, 0).</summary>
    internal static string Chiffres(string? s)
    {
        var c = new string((s ?? "").Where(char.IsAsciiDigit).ToArray());
        return c.Length > 9 ? c[^9..] : c;
    }

    private static IResult Conflit(Partenaire d) => Results.Conflict(new
    {
        message = $"Un client ou partenaire existe déjà avec cet identifiant : {Citer(d)}.",
        id = d.Id,
    });

    internal static async Task<Partenaire?> TrouverDoublon(PartenairesDbContext db, string? ice, string? cin, Guid? sauf)
    {
        if (ice is null && cin is null) return null;
        return await db.Partenaires.AsNoTracking()
            .Where(p => p.Id != sauf)
            .FirstOrDefaultAsync(p => (ice != null && p.Ice == ice) || (cin != null && p.Cin == cin));
    }

    internal static Dictionary<string, string[]> Valider(PartenaireInput i)
    {
        var e = new Dictionary<string, string[]>();
        if (!TypesPartenaire.Labels.ContainsKey(i.Type)) e["type"] = ["Type inconnu."];
        if (i.Nature == Natures.Morale)
        {
            if (string.IsNullOrWhiteSpace(i.RaisonSociale)) e["raisonSociale"] = ["La raison sociale est obligatoire."];
            var ice = Clean(i.Ice);
            if (ice is not null && (ice.Length != 15 || !ice.All(char.IsDigit))) e["ice"] = ["L'ICE comporte 15 chiffres."];
        }
        else if (i.Nature == Natures.Physique)
        {
            if (string.IsNullOrWhiteSpace(i.NomFamille)) e["nomFamille"] = ["Le nom est obligatoire."];
            if (string.IsNullOrWhiteSpace(i.Prenom)) e["prenom"] = ["Le prénom est obligatoire."];
        }
        else if (i.Nature == Natures.Autre)
        {
            if (string.IsNullOrWhiteSpace(i.RaisonSociale)) e["raisonSociale"] = ["Le nom est obligatoire."];
        }
        else e["nature"] = ["Nature inconnue."];
        var email = Clean(i.Email);
        if (email is not null && !email.Contains('@')) e["email"] = ["Adresse e-mail invalide."];
        foreach (var (champ, valeur, max) in Longueurs(i))
            if (Clean(valeur)?.Length > max) e.TryAdd(champ, [$"{max} caractères au plus."]);
        return e;
    }

    /// <summary>Longueurs admises, celles des colonnes : une valeur trop longue se signale au lieu d'échouer à l'enregistrement.</summary>
    private static (string Champ, string? Valeur, int Max)[] Longueurs(PartenaireInput i) =>
    [
        ("raisonSociale", i.RaisonSociale, 200), ("rc", i.Rc, 50), ("identifiantFiscal", i.IdentifiantFiscal, 30), ("patente", i.Patente, 30),
        ("civilite", i.Civilite, 10), ("nomFamille", i.NomFamille, 100), ("prenom", i.Prenom, 100), ("cin", i.Cin, 20), ("nationalite", i.Nationalite, 60),
        ("lieuNaissance", i.LieuNaissance, 100), ("adresse", i.Adresse, 300), ("ville", i.Ville, 100), ("telephone", i.Telephone, 30), ("email", i.Email, 200),
    ];

    /// <summary>Vrai si l'enregistrement a échoué parce qu'un ICE ou une CIN vient d'être pris par une autre fiche.</summary>
    internal static bool IdentifiantPris(DbUpdateException e) => e.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };

    internal static void Appliquer(Partenaire p, PartenaireInput i)
    {
        p.Type = i.Type;
        p.Nature = i.Nature;
        var autre = i.Nature == Natures.Autre;
        var morale = i.Nature == Natures.Morale;
        var physique = i.Nature == Natures.Physique;
        p.RaisonSociale = morale || autre ? Clean(i.RaisonSociale) : null;
        p.Ice = morale ? Clean(i.Ice) : null;
        p.Rc = morale ? Clean(i.Rc) : null;
        p.IdentifiantFiscal = morale ? Clean(i.IdentifiantFiscal) : null;
        p.Patente = morale ? Clean(i.Patente) : null;
        p.Civilite = physique ? Clean(i.Civilite) : null;
        p.Nom = physique ? Clean(i.NomFamille) : null;
        p.Prenom = physique ? Clean(i.Prenom) : null;
        p.Cin = physique ? Clean(i.Cin)?.ToUpperInvariant() : null;
        p.Nationalite = physique ? Clean(i.Nationalite) : null;
        p.DateNaissance = physique ? i.DateNaissance : null;
        p.LieuNaissance = physique ? Clean(i.LieuNaissance) : null;
        p.Adresse = Clean(i.Adresse);
        p.Ville = Clean(i.Ville);
        p.Telephone = Clean(i.Telephone);
        p.Email = Clean(i.Email);
        p.ExonereTva = i.ExonereTva;
        // L'attestation n'a de sens que pour un client exonéré.
        p.AttestationNumero = i.ExonereTva ? Clean(i.AttestationNumero) : null;
        p.AttestationExpiration = i.ExonereTva ? i.AttestationExpiration : null;
    }

    private static PartenaireDetail ToDetail(Partenaire p) => new(p.Id, p.Type, p.Nature, p.NomAffiche,
        p.RaisonSociale, p.Ice, p.Rc, p.IdentifiantFiscal, p.Patente,
        p.Civilite, p.Nom, p.Prenom, p.Cin, p.Nationalite, p.DateNaissance, p.LieuNaissance,
        p.Adresse, p.Ville, p.Telephone, p.Email, p.ExonereTva, p.Archive, p.CreatedAt, p.UpdatedAt,
        p.Contacts.OrderBy(c => c.Nom).Select(c => new ContactDto(c.Id, c.Nom, c.Fonction, c.Telephone, c.Email)).ToList(),
        p.AttestationNumero, p.AttestationExpiration, p.Provenance, p.AVerifier, p.VerifieLe, p.VerifiePar, Version(p), p.Supprime);

    private static string Version(Partenaire p) => (p.UpdatedAt?.Ticks ?? 0).ToString();
}
