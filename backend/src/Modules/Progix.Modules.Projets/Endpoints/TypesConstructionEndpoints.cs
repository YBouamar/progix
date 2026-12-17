using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record TypeConstructionInput(string? Code, string? Libelle, bool Actif, decimal? Forfait = null);
public record TypesConstructionInput(List<TypeConstructionInput>? Types);

/// <summary>Types de construction proposés à la création d'un projet : liste ordonnée, réglée par les fonctions qui ont l'écriture sur le module « Types de construction » (Paramétrage, ou boutons de la fiche du projet).</summary>
public static class TypesConstructionEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/parametres/types-construction").WithTags("Paramétrage").RequireAuthorization();
        g.MapGet("/", async (ProjetsDbContext db, IEnumerable<IUsagesTypeConstruction> usagesTypes, ClaimsPrincipal user) => Results.Ok(await Vue(db, usagesTypes, Modifiable(user))));
        // L'écriture est réservée par la fonctionnalité « Types de construction », pour toute la route.
        g.MapPut("/", async (TypesConstructionInput input, ProjetsDbContext db, IEnumerable<IUsagesTypeConstruction> usagesTypes, ClaimsPrincipal user) =>
        {
            var liste = (input.Types ?? []).Select(t => t with { Libelle = t.Libelle?.Trim() }).ToList();
            if (liste.Any(t => string.IsNullOrEmpty(t.Libelle))) return ProjetsEndpoints.Conflit("Chaque type a un libellé.");
            if (liste.Any(t => t.Libelle!.Length > 60)) return ProjetsEndpoints.Conflit("Un libellé compte au plus 60 caractères.");
            if (liste.GroupBy(t => t.Libelle!.ToUpperInvariant()).FirstOrDefault(x => x.Count() > 1) is { } double_)
                return ProjetsEndpoints.Conflit($"Le type « {double_.First().Libelle} » figure deux fois.");
            if (liste.Any(t => t.Forfait is < 0 or > 100000)) return ProjetsEndpoints.Conflit("Le forfait d'un type est un nombre positif (DH/m²), ou vide pour suivre la grille.");
            if (!liste.Any(t => t.Actif)) return ProjetsEndpoints.Conflit("Au moins un type doit rester proposé.");
            var existants = await db.TypesConstruction.ToListAsync();
            if (liste.Any(t => t.Code is { } c && existants.All(e => e.Code != c))) return ProjetsEndpoints.Conflit("Un type de la liste n'existe plus : rechargez la page.");
            // Un type porté par un projet ou une demande de devis ne se supprime pas : il se désactive, et ces pièces gardent son libellé.
            var retires = existants.Where(e => liste.All(t => t.Code != e.Code)).ToList();
            foreach (var r in retires)
                if (await RefusSuppression(r, usagesTypes) is { } refus) return ProjetsEndpoints.Conflit(refus);
            db.TypesConstruction.RemoveRange(retires);
            var pris = existants.Select(e => e.Code).ToHashSet();
            for (var i = 0; i < liste.Count; i++)
            {
                var t = existants.FirstOrDefault(e => e.Code == liste[i].Code);
                if (t is null) db.TypesConstruction.Add(t = new TypeConstructionParam { Code = NouveauCode(liste[i].Libelle!, pris) });
                t.Libelle = liste[i].Libelle!;
                t.Actif = liste[i].Actif;
                t.ForfaitFixe = liste[i].Forfait is > 0 ? Math.Round(liste[i].Forfait!.Value, 2) : null;
                t.Ordre = i;
                t.UpdatedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync();
            TypesConstruction.Charger(await db.TypesConstruction.AsNoTracking().ToListAsync());
            return Results.Ok(await Vue(db, usagesTypes, true));
        });

        // Suppression d'un seul type, par son code : refusée s'il est utilisé, avec l'invitation à le désactiver.
        g.MapDelete("/{code}", async (string code, ProjetsDbContext db, IEnumerable<IUsagesTypeConstruction> usagesTypes) =>
        {
            var t = await db.TypesConstruction.FirstOrDefaultAsync(x => x.Code == code);
            if (t is null) return Results.NotFound();
            if (await RefusSuppression(t, usagesTypes) is { } refus) return ProjetsEndpoints.Conflit(refus);
            if (!await db.TypesConstruction.AnyAsync(x => x.Code != code && x.Actif)) return ProjetsEndpoints.Conflit("Au moins un type doit rester proposé.");
            db.TypesConstruction.Remove(t);
            await db.SaveChangesAsync();
            TypesConstruction.Charger(await db.TypesConstruction.AsNoTracking().ToListAsync());
            return Results.Ok(await Vue(db, usagesTypes, true));
        });
    }

    /// <summary>Phrase prête à afficher si le type est utilisé (donc non supprimable, mais désactivable), sinon null.</summary>
    internal static async Task<string?> RefusSuppression(TypeConstructionParam type, IEnumerable<IUsagesTypeConstruction> usagesTypes)
    {
        var usages = await UsagesAsync(type.Code, usagesTypes);
        return usages.Count == 0 ? null : MessageRefus(type.Libelle, usages);
    }

    /// <summary>Message de refus : ce qui retient le type, et la solution (le désactiver).</summary>
    internal static string MessageRefus(string libelle, IReadOnlyList<UsageReferentiel> usages) =>
        $"Le type « {libelle} » est utilisé par {string.Join(" et ", usages.Select(u => $"{u.Nombre} {u.Libelle}"))} : il ne peut pas être supprimé. Désactivez-le (décochez « Proposé ») : il ne sera plus proposé dans les listes et les pièces existantes gardent son libellé.";

    internal static async Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(string code, IEnumerable<IUsagesTypeConstruction> usagesTypes)
    {
        var usages = new List<UsageReferentiel>();
        foreach (var m in usagesTypes) usages.AddRange(await m.UsagesAsync(code));
        return usages;
    }

    /// <summary>Code stable d'un nouveau type, tiré de son libellé : « Bâtiment industriel » donne « batiment_industriel ».</summary>
    internal static string NouveauCode(string libelle, HashSet<string> pris)
    {
        var sb = new StringBuilder();
        foreach (var c in libelle.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsAsciiLetterOrDigit(c) ? c : '_');
        }
        var baseCode = string.Join('_', sb.ToString().Split('_', StringSplitOptions.RemoveEmptyEntries));
        if (baseCode.Length == 0) baseCode = "type";
        if (baseCode.Length > 34) baseCode = baseCode[..34];
        var code = baseCode;
        for (var n = 2; !pris.Add(code); n++) code = $"{baseCode}_{n}";
        return code;
    }

    private static bool Modifiable(ClaimsPrincipal user) => user.Peut(Droits.TypesConstruction, Droits.Modification);

    private static async Task<object> Vue(ProjetsDbContext db, IEnumerable<IUsagesTypeConstruction> usagesTypes, bool modifiable)
    {
        var types = await db.TypesConstruction.AsNoTracking().OrderBy(t => t.Ordre).ToListAsync();
        var utilisations = new Dictionary<string, int>();
        var detail = new Dictionary<string, string>();
        foreach (var t in types)
        {
            var usages = await UsagesAsync(t.Code, usagesTypes);
            utilisations[t.Code] = usages.Sum(u => u.Nombre);
            detail[t.Code] = string.Join(", ", usages.Select(u => $"{u.Nombre} {u.Libelle}"));
        }
        return new
        {
            modifiable,
            types = types.Select(t => new { code = t.Code, libelle = t.Libelle, actif = t.Actif, forfait = t.ForfaitFixe, projets = utilisations[t.Code], usage = detail[t.Code] }),
        };
    }
}
