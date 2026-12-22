using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Ordres de fabrication imprimables (décidé le 2026-12-14) : la commande usine d'une dalle de post-tension (tendons et accessoires,
/// depuis la Logistique) et la fabrication d'une zone des autres activités (articles prévus et lots rattachés, depuis « Zones et suivi »).
/// Aucune donnée nouvelle : le numéro est la référence de la dalle ou de la zone. Mise en page par le module Facturation, dans la couleur
/// de la société du projet. Société et droits : contrôlés par le chemin (projet ou commande ouverts par leur identifiant).
/// </summary>
public static class OrdresFabricationEndpoints
{
    private static readonly CultureInfo Fr = new("fr-FR");
    private static string Qte(decimal v) => v.ToString("#,0.##", Fr);
    /// <summary>Longueurs et métrages : toujours deux décimales, au format français.</summary>
    private static string M(decimal v) => FormatFr.Nombre(v);
    private static string Date(DateTime utc) => HeureMaroc.Locale(utc).ToString("dd/MM/yyyy");

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/logistique/commandes/{commandeId:guid}/pdf", async (Guid commandeId, ProjetsDbContext db, IPartenairesLookup partenaires, IRenduPdfPiece rendu) =>
        {
            var row = await (
                from c in db.CommandesUsine.AsNoTracking()
                join e in db.Etapes.AsNoTracking() on new { c.DalleId, Numero = Etapes.CommandeUsine } equals new { e.DalleId, e.Numero }
                join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id
                where c.Id == commandeId && e.FaitLe != null
                select new { c, e, d, p }).FirstOrDefaultAsync();
            if (row is null) return Results.NotFound();
            var client = await partenaires.LegalAsync(row.p.ClientId);
            var pdf = await rendu.RendreAsync(CommandeUsine(row.c, row.e, row.d, row.p, client?.Nom ?? ""));
            return pdf is null ? Results.Conflict(new { message = "L'entité émettrice n'est pas paramétrée." }) : Results.File(pdf, "application/pdf", $"OF-{row.p.Code}-{row.d.Suffixe}-{row.c.Numero}.pdf");
        }).WithTags("Logistique").RequireAuthorization().Exige(Droits.Logistique);

        app.MapGet("/api/projets/{id:guid}/suivi-activite/zones/{dalleId:guid}/pdf", async (Guid id, Guid dalleId, ProjetsDbContext db, IPartenairesLookup partenaires, IRenduPdfPiece rendu) =>
        {
            var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            var d = await db.Dalles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dalleId && x.ProjetId == id);
            if (p is null || d is null) return Results.NotFound();
            if (p.Activite == Activites.PostTension) return Results.Conflict(new { message = "Une dalle de post-tension se fabrique sur sa commande usine (Logistique)." });
            var activite = await db.Activites.AsNoTracking().FirstOrDefaultAsync(a => a.Code == p.Activite);
            var besoins = await db.BesoinsZone.AsNoTracking().Where(b => b.DalleId == dalleId).OrderBy(b => b.Designation).ToListAsync();
            var lots = await db.LotsZone.AsNoTracking().Where(l => l.DalleId == dalleId).OrderBy(l => l.CreatedAt).ToListAsync();
            var client = await partenaires.LegalAsync(p.ClientId);
            var pdf = await rendu.RendreAsync(Zone(p, d, activite?.Libelle ?? p.Activite, client?.Nom ?? "", besoins, lots, DateTime.UtcNow));
            return pdf is null ? Results.Conflict(new { message = "L'entité émettrice n'est pas paramétrée." }) : Results.File(pdf, "application/pdf", $"OF-{p.Code}-{d.Suffixe}.pdf");
        }).WithTags("Projets - suivi par activité").RequireAuthorization();
    }

    private static string Emplacement(Dalle d) => string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau), d.Detail }.Where(s => !string.IsNullOrWhiteSpace(s)));
    private static string? Chantier(Projet p) => string.Join(", ", new[] { p.Adresse, p.Ville }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } a ? a : null;

    /// <summary>Commande usine d'une dalle : tendons un par un, synthèse par système, accessoires, modifications après soumission.</summary>
    internal static PiecePdf CommandeUsine(CommandeUsine c, EtapeDalle e, Dalle d, Projet p, string client)
    {
        var reference = $"{p.Code}-{d.Suffixe}";
        var demandee = c.Numero > 1 ? c.CreatedAt : e.FaitLe ?? c.CreatedAt;
        var refs = new List<KeyValuePair<string, string>> { new("Projet", $"{p.Code} · {p.Libelle}") };
        if (Emplacement(d) is { Length: > 0 } emp) refs.Add(new("Dalle", emp));
        if (c.Surface is { } s) refs.Add(new("Surface commandée", $"{Qte(s)} m²"));
        if (e.FaitPar is not null && c.Numero == 1) refs.Add(new("Demandée par", e.FaitPar));
        if (e.ValidationTechniqueLe is { } vt) refs.Add(new("Validation technique", $"{e.ValidationTechniquePar} le {Date(vt)}"));
        if (e.ValidationAdministrativeLe is { } va) refs.Add(new("Validation administrative", $"{e.ValidationAdministrativePar} le {Date(va)}"));
        var suivi = c.Etat(e.Validee) switch
        {
            Domain.CommandeUsine.Preparee => $"Préparée le {Date(c.FabricationLe!.Value)}",
            Domain.CommandeUsine.Envoyee => $"Envoyée au chantier le {Date(c.LivreeLe!.Value)}",
            Domain.CommandeUsine.Recue => $"Reçue au chantier le {Date(c.RecueLe!.Value)}",
            _ => null,
        };
        if (suivi is not null) refs.Add(new("Suivi", suivi));

        var tendons = c.Tendons().ToList();
        var tableaux = new List<TableauPiecePdf>
        {
            new($"Tendons ({tendons.Count})", [new("N°", 2.4), new("Type", 2.0), new("Sens", 1.8), new("Longueur (m)", 3.0, true), new("Torons (m)", 3.0, true), new("Ancrages", 2.4, true)],
                tendons.Select(t => (IReadOnlyList<string>)[t.Numero, $"S{t.Torons}", t.Sens, M(t.Longueur), M(t.Longueur * t.Torons), t.Ancrages.ToString()]).ToList(), Vide: "Aucun tendon."),
            new("Synthèse par type d'ancrage", [new("Type", 3.0), new("Tendons", 3.0, true), new("Gaine (m)", 3.6, true), new("Torons (m)", 3.6, true), new("Ancrages", 3.0, true)],
                tendons.GroupBy(t => t.Torons).OrderBy(g => g.Key).Select(g => (IReadOnlyList<string>)[$"S{g.Key}", g.Count().ToString(), M(g.Sum(t => t.Longueur)), M(g.Sum(t => t.Longueur * t.Torons)), g.Sum(t => t.Ancrages).ToString()]).ToList(), 3),
        };
        if (c.Accessoires.Count > 0)
            tableaux.Add(new("Accessoires", [new("Accessoire", 12.4), new("Quantité", 5.0, true)],
                c.Accessoires.Select(a => (IReadOnlyList<string>)[a.Libelle, $"{a.Quantite}{(a.Unite is null ? "" : $" {a.Unite}")}"]).ToList()));
        // Changements faits après la soumission : ce que l'usine doit voir (la création d'un complément n'en est pas un).
        var modifs = c.Modifications.OrderBy(m => m.Le).Skip(c.Numero > 1 ? 1 : 0).ToList();
        if (modifs.Count > 0)
            tableaux.Add(new("Modifications après la soumission", [new("Date", 2.6), new("Par", 3.6), new("Changements", 11.2)],
                modifs.Select(m => (IReadOnlyList<string>)[Date(m.Le), m.Par, string.Join(" ; ", m.Changements)]).ToList()));

        return new PiecePdf(p.Entite, c.Annulee ? "ORDRE DE FABRICATION (ANNULÉ)" : "ORDRE DE FABRICATION", reference,
            $"Demandée le {Date(demandee)}", c.Numero > 1 ? $"Commande usine complémentaire n° {c.Numero}" : "Commande usine",
            "Client", client, Chantier(p) is { } ch ? $"Chantier : {ch}" : null, null, refs, tableaux,
            Annulation: c.Annulee ? $"Commande annulée le {Date(c.AnnuleeLe!.Value)} par {c.AnnuleePar} : {c.MotifAnnulation}" : null,
            Cases: ["Préparée par : nom, date et signature", "Reçue au chantier par : nom, date et signature"]);
    }

    /// <summary>Fabrication d'une zone d'une autre activité : articles prévus, quantité couverte par les lots, lots rattachés.</summary>
    internal static PiecePdf Zone(Projet p, Dalle d, string activite, string client, IReadOnlyList<BesoinZone> besoins, IReadOnlyList<LotZone> lots, DateTime edition)
    {
        var refs = new List<KeyValuePair<string, string>> { new("Projet", $"{p.Code} · {p.Libelle}"), new("Activité", activite) };
        if (Emplacement(d) is { Length: > 0 } emp) refs.Add(new("Zone", emp));
        if (d.Surface > 0) refs.Add(new("Surface", $"{Qte(d.Surface)} m²"));
        var tableaux = new List<TableauPiecePdf>
        {
            new("Articles à fabriquer", [new("Article", 8.4), new("Prévu", 3.0, true), new("Lots rattachés", 3.0, true), new("Reste", 3.0, true)],
                besoins.Select(b =>
                {
                    var pris = lots.Where(l => l.ArticleId == b.ArticleId).Sum(l => l.Quantite);
                    return (IReadOnlyList<string>)[b.Designation, $"{Qte(b.Quantite)} {b.Unite}", $"{Qte(pris)} {b.Unite}", $"{Qte(Math.Max(0, b.Quantite - pris))} {b.Unite}"];
                }).ToList(), 3, "Aucune quantité prévue pour cette zone."),
            new("Lots de production rattachés", [new("Lot", 4.4), new("Article", 6.4), new("Quantité", 2.8, true), new("Rattaché par", 3.8)],
                lots.Select(l => (IReadOnlyList<string>)[l.NumeroLot, l.Designation, $"{Qte(l.Quantite)} {l.Unite}", $"{l.Par}, le {Date(l.CreatedAt)}"]).ToList(), Vide: "Aucun lot rattaché."),
        };
        return new PiecePdf(p.Entite, "ORDRE DE FABRICATION", $"{p.Code}-{d.Suffixe}", $"Édité le {Date(edition)}", "Fabrication de la zone",
            "Client", client, Chantier(p) is { } ch ? $"Chantier : {ch}" : null, null, refs, tableaux,
            Cases: ["Production : nom, date et signature", "Contrôle : nom, date et signature"]);
    }
}
