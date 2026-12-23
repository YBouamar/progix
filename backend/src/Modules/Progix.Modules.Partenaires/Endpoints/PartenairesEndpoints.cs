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

        g.MapGet("/", async (PartenairesDbContext db, string? type, string? q, bool? archives, bool? aVerifier, [AsParameters] FiltresPartenaires filtres, int page = 1, int pageSize = 20) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = filtres.Appliquer(db.Partenaires.AsNoTracking().Where(p => p.Archive == (archives ?? false)));
            if (FiltresListe.Valeurs(type) is { Length: > 0 } types) query = query.Where(p => types.Contains(p.Type));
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
                r.P.ExonereTva, r.P.Archive, r.Nb, r.P.EntiteGroupe, r.P.AVerifier)).ToList();
            return Results.Ok(new PagedResult<PartenaireListItem>(items, total, page, pageSize));
        });

        // Recherche de clients en lecture seule pour les sélecteurs des ventes directes et des groupes de clients :
        // ces fonctions vendent à des clients existants sans ressaisie, sans avoir le droit « Clients et partenaires ».
        // Hors du chemin /api/partenaires, que le contrôle des droits réserve à ce droit ; seuls le nom, le type et la ville sortent.
        app.MapGet("/api/clients/recherche", async (PartenairesDbContext db, string? q, string? type, int pageSize = 8) =>
        {
            pageSize = Math.Clamp(pageSize, 1, 50);
            var query = db.Partenaires.AsNoTracking().Where(p => !p.Archive);
            if (!string.IsNullOrWhiteSpace(type)) query = query.Where(p => p.Type == type);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                query = query.Where(p =>
                    EF.Functions.ILike(p.RaisonSociale ?? "", like) || EF.Functions.ILike(p.Nom ?? "", like) ||
                    EF.Functions.ILike(p.Prenom ?? "", like) || EF.Functions.ILike(p.Ice ?? "", like) ||
                    EF.Functions.ILike(p.Cin ?? "", like) || EF.Functions.ILike(p.Ville ?? "", like));
            }
            var total = await query.CountAsync();
            var rows = await query.OrderBy(p => p.RaisonSociale ?? p.Nom).Take(pageSize).ToListAsync();
            return Results.Ok(new
            {
                items = rows.Select(p => new { id = p.Id, nom = p.NomAffiche, type = p.Type, typeLabel = TypesPartenaire.Labels.GetValueOrDefault(p.Type, p.Type), ville = p.Ville }),
                total, page = 1, pageSize,
            });
        }).WithTags("Clients et partenaires").RequireAuthorization()
          .Exige(u => PeutChercherClients(u), "Votre fonction ne permet pas de rechercher des clients.");

        g.MapGet("/compteurs", async (PartenairesDbContext db) =>
        {
            var parType = await db.Partenaires.Where(p => !p.Archive)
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
            var existant = await TrouverDoublon(db, ice, cin, sauf);
            return Results.Ok(new { doublon = existant is not null, id = existant?.Id, nom = existant?.NomAffiche });
        });

        // Doublons probables, toutes catégories : même nom (sans accents, casse ni ponctuation) ou même téléphone.
        // Simple avertissement : seuls l'ICE et la CIN bloquent l'enregistrement. Règle commune : DoublonsPartenaires.
        g.MapGet("/doublons-probables", async (PartenairesDbContext db, string? nom, string? telephone, Guid? sauf) =>
            Results.Ok((await DoublonsPartenaires.ProbablesAsync(db, nom, telephone, sauf))
                .Select(x => new { id = x.Partenaire.Id, nom = x.Partenaire.NomAffiche, ville = x.Partenaire.Ville, motif = x.Libelle })));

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
        }).Exige(Droits.Clients, Droits.Modification);

        g.MapPut("/{id:guid}", async (Guid id, PartenaireInput input, PartenairesDbContext db) =>
        {
            var p = await db.Partenaires.Include(x => x.Contacts).FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (input.Version is not null && input.Version != Version(p))
                return Results.Conflict(new { message = "Cette fiche a changé depuis son ouverture (autre personne, ou informations reçues du client) : fermez-la et rouvrez-la avant de la modifier." });
            // Société du groupe : l'identité suit le Paramétrage, seuls les contacts se modifient ici.
            if (p.EntiteGroupe is not null) return await ContactsSeulement(db, p, input);
            var erreurs = Valider(input);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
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
        }).Exige(Droits.Clients, Droits.Modification);

        g.MapPost("/{id:guid}/archive", async (Guid id, bool archive, PartenairesDbContext db) =>
        {
            var p = await db.Partenaires.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (archive && p.EntiteGroupe is not null) return Results.Conflict(new { message = "La fiche d'une société du groupe ne s'archive pas." });
            p.Archive = archive;
            p.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Exige(Droits.Clients, Droits.Modification);
    }

    /// <summary>Fonctions qui choisissent un client existant : clients et partenaires, ventes directes (devis, livraisons, factures) et groupes de clients.</summary>
    internal static bool PeutChercherClients(System.Security.Claims.ClaimsPrincipal u) =>
        u.Peut(Droits.Clients) || u.Peut(Droits.NegoceDevis) || u.Peut(Droits.NegoceGroupes) || u.Peut(Droits.NegoceLivraisons) || u.Peut(Droits.NegoceFactures);

    private static async Task<IResult> ContactsSeulement(PartenairesDbContext db, Partenaire p, PartenaireInput input)
    {
        p.UpdatedAt = DateTime.UtcNow;
        db.Contacts.RemoveRange(p.Contacts);
        foreach (var c in (input.Contacts ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Nom)))
            db.Contacts.Add(new Contact { PartenaireId = p.Id, Nom = c.Nom.Trim(), Fonction = Clean(c.Fonction), Telephone = Clean(c.Telephone), Email = Clean(c.Email) });
        await db.SaveChangesAsync();
        return Results.Ok(ToDetail(await db.Partenaires.AsNoTracking().Include(x => x.Contacts).FirstAsync(x => x.Id == p.Id)));
    }

    internal static string? Clean(string? s) => DoublonsPartenaires.Net(s);

    /// <summary>Message du doublon bloquant, le même pour l'écran et pour l'activité commerciale.</summary>
    internal static string MessageDoublon(string nom) => $"Un client ou partenaire existe déjà avec cet identifiant : {nom}.";

    private static IResult Conflit(Partenaire d) => Results.Conflict(new { message = MessageDoublon(d.NomAffiche), id = d.Id });

    /// <summary>Premier doublon bloquant (ICE ou CIN identique), règle commune de <see cref="DoublonsPartenaires"/>.</summary>
    internal static async Task<Partenaire?> TrouverDoublon(PartenairesDbContext db, string? ice, string? cin, Guid? sauf) =>
        (await DoublonsPartenaires.BloquantsAsync(db, ice, cin, sauf)).FirstOrDefault();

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
        p.AttestationNumero, p.AttestationExpiration, p.EntiteGroupe, p.Provenance, p.AVerifier, p.VerifieLe, p.VerifiePar, Version(p));

    private static string Version(Partenaire p) => (p.UpdatedAt?.Ticks ?? 0).ToString();
}
