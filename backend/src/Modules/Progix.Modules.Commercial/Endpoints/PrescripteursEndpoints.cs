using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Endpoints.FichesEndpoints;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Prescripteurs (/api/commercial/prescripteurs), lot 5 : ce sont des partenaires de PROGIX de tout type (décision D12, le maître d'ouvrage se
/// choisit parmi tous les partenaires), créés par <see cref="IPartenairesEcriture"/> avec la règle des doublons de la fiche partenaire.
/// Leurs téléphones et courriels sont masqués sans le droit « com_coordonnees ». Concurrents : lecture pour la saisie d'une perte.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class PrescripteursEndpoints
{
    /// <summary>Types proposés d'office dans l'onglet des prescripteurs ; tout autre partenaire apparaît s'il est cité dans une affaire.</summary>
    public static readonly string[] TypesPrescripteur = ["maitre_ouvrage", "architecte", "bet", "bct"];

    public record SaisiePrescripteur(string? Type, string? Nom, string? Ville, string? Telephone, string? Email, SaisieContact? Contact, bool? MalgreDoublonsProbables);

    public static void Map(IEndpointRouteBuilder app)
    {
        // Recherche de partenaires en lecture seule pour rattacher une fiche (écran des fiches, lot 11) : nom, type et ville, aucune coordonnée.
        // Ouverte à qui écrit sur une fiche, sans le droit « Clients et partenaires » ; sociétés du groupe exclues (D18).
        app.MapGet("/api/commercial/partenaires", async (string? q, int? pageSize, IPartenairesLookup partenaires) =>
        {
            var texte = (q ?? "").Trim();
            if (texte.Length < 2) return Results.Ok(new { total = 0, items = Array.Empty<object>() });
            var fiches = await partenaires.FichesAsync(await partenaires.RechercherAsync(texte));
            var retenus = fiches.Values.Where(p => p.EntiteGroupe is null).OrderBy(p => p.Nom).Take(Math.Clamp(pageSize ?? 20, 1, 50)).ToList();
            var identites = await partenaires.IdentitesAsync(retenus.Select(p => p.Id));
            return Results.Ok(new
            {
                total = retenus.Count,
                items = retenus.Select(p => new { id = p.Id, nom = p.Nom, type = p.Type, typeLabel = LibellesTypesPartenaire.Libelle(p.Type), ville = identites.GetValueOrDefault(p.Id)?.Ville }),
            });
        }).WithTags("Commercial : prescripteurs").RequireAuthorization()
            .Exige(u => u.Peut(Droits.ComTiers, Droits.Modification) || u.Peut(Droits.ComProspects, Droits.Modification), "Vous ne pouvez pas rattacher de fiche à un partenaire.");

        var g = app.MapGroup("/api/commercial/prescripteurs").WithTags("Commercial : prescripteurs").RequireAuthorization()
            .Exige(u => u.Peut(Droits.ComTiers) || u.Peut(Droits.ComAffaires) || u.Peut(Droits.ComProspects), "Vous n'avez pas accès aux prescripteurs.");

        // Sans texte : partenaires des types prescripteurs et ceux cités dans une affaire. Avec texte : tout partenaire au nom approchant (D12).
        g.MapGet("/", async (string? q, string? type, CommercialDbContext db, IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            var texte = (q ?? "").Trim();
            var trouves = await partenaires.RechercherAsync(texte);
            var cites = await db.Affaires.AsNoTracking()
                .Select(a => new { a.MaitreOuvrageId, a.ArchitecteId, a.BetId, a.BctId }).ToListAsync();
            var usages = cites.SelectMany(a => new[] { a.MaitreOuvrageId, a.ArchitecteId, a.BetId, a.BctId }).OfType<Guid>()
                .GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count());
            var ids = texte.Length > 0 ? trouves : trouves.Concat(usages.Keys).Distinct().ToList();
            var fiches = await partenaires.FichesAsync(ids);
            var retenus = fiches.Values.Where(p => p.EntiteGroupe is null)
                .Where(p => type is not null ? p.Type == type : texte.Length > 0 || TypesPrescripteur.Contains(p.Type) || usages.ContainsKey(p.Id))
                .OrderBy(p => p.Nom).Take(200).ToList();
            var identites = await partenaires.IdentitesAsync(retenus.Select(p => p.Id));
            var coordonnees = await partenaires.CoordonneesAsync(retenus.Select(p => p.Id));
            return Results.Ok(new
            {
                peutCreer = PeutCreer(user),
                coordonneesMasquees = !Perimetre.VoitCoordonnees(user),
                items = retenus.Select(p =>
                {
                    var c = coordonnees.GetValueOrDefault(p.Id);
                    var contact = c?.Contacts.FirstOrDefault();
                    return new
                    {
                        id = p.Id, nom = p.Nom, type = p.Type, typeLabel = LibellesTypesPartenaire.Libelle(p.Type), ville = identites.GetValueOrDefault(p.Id)?.Ville,
                        telephone = Coord(user, c?.Telephone), email = Coord(user, c?.Email),
                        contact = contact is null ? null : new { nom = contact.Nom, fonction = contact.Fonction, telephone = Coord(user, contact.Telephone), email = Coord(user, contact.Email) },
                        affaires = usages.GetValueOrDefault(p.Id),
                    };
                }),
            });
        });

        // Création d'un prescripteur : un partenaire, contrôlé comme la fiche partenaire (doublons, longueurs) ; nature « autre », un nom suffit.
        g.MapPost("/", async (SaisiePrescripteur s, IPartenairesEcriture ecriture, ClaimsPrincipal user) =>
        {
            if (!PeutCreer(user)) return RefusEntite.Refuser("Vous ne pouvez pas créer de prescripteur.");
            var nom = Net(s.Nom);
            if (nom is null || nom.Length < 2) return Results.ValidationProblem(new Dictionary<string, string[]> { ["nom"] = ["Le nom est obligatoire."] });
            if (Net(s.Type) is not { } type) return Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["Choisissez le type de prescripteur."] });
            List<ContactPartenaire> contacts = s.Contact is { } c && Net(c.Nom) is { } cn ? [new ContactPartenaire(cn, Net(c.Fonction), Net(c.Telephone), Net(c.Email))] : [];
            var r = await ecriture.CreerAsync(new NouveauPartenaire(type, Rattachement.Autre, nom, null, null, null, null, null, null, Net(s.Ville), Net(s.Telephone), Net(s.Email), contacts),
                s.MalgreDoublonsProbables == true, user.UserName());
            if (r.Id is null)
                return Results.Conflict(new
                {
                    message = r.Refus ?? "Création refusée.", confirmable = r.Doublons.Bloquants.Count == 0 && r.Doublons.Probables.Count > 0, partenaires = Doublons(r.Doublons, user),
                });
            return Results.Ok(new { id = r.Id });
        });

        g.MapGet("/concurrents", async (string? q, CommercialDbContext db) =>
        {
            var requete = db.Concurrents.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q)) requete = requete.Where(c => EF.Functions.ILike(c.Nom, $"%{q.Trim()}%"));
            return Results.Ok(await requete.OrderBy(c => c.Nom).Take(100).Select(c => new { id = c.Id, nom = c.Nom, ville = c.Ville }).ToListAsync());
        });
    }

    private static bool PeutCreer(ClaimsPrincipal u) => u.Peut(Droits.ComTiers, Droits.Modification) || u.Peut(Droits.ComAffaires, Droits.Modification);
}
