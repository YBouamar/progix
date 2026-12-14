using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Application;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Negoce.Application.Reponses;

namespace Progix.Modules.Negoce.Endpoints;

/// <summary>
/// Impression des pièces du négoce qui ne se signent pas (décidé le 2026-12-14) : bon de commande client (commande de vente),
/// bon de commande fournisseur (commande d'achat) et ordre de fabrication de l'usine (déclaration de production, avec son lot).
/// Mise en page par le module Facturation, dans la charte des PDF et la couleur de la société. Droits : ceux de la pièce
/// (contrôle des droits par chemin) ; société : contrôle des pièces ouvertes par leur identifiant.
/// </summary>
public static class ImpressionsEndpoints
{
    private static readonly CultureInfo Fr = new("fr-FR");
    private static string Qte(decimal v) => v.ToString("#,0.####", Fr);
    private static string Nb(decimal v) => FormatFr.Nombre(v);
    private static string Date(DateOnly d) => d.ToString("dd/MM/yyyy");

    public static void Map(IEndpointRouteBuilder app)
    {
        // Bon de commande client : la commande de vente, document interne non signé (pas de QR code).
        app.MapGet("/api/negoce/commandes/{id:guid}/pdf", async (Guid id, NegoceDbContext db, IPartenairesLookup partenaires, IRenduPdfVente rendu) =>
        {
            var d = await DevisEndpoints.Charger(db, id, TypesVente.Commande, suivi: false);
            if (d is null) return Results.NotFound();
            var client = await partenaires.LegalAsync(d.ClientId);
            var donnees = new DocumentVentePdf(d.Type, d.Numero, d.Entite, d.DateDocument, d.Echeance, d.ClientNom, client?.Adresse, client?.Identifiants, d.ProjetCode, d.ParentNumero, d.TauxTva,
                d.Lignes.OrderBy(l => l.CreatedAt).Select(l => new LigneVentePdf(l.Code, l.Designation, l.Unite, l.Quantite, l.PrixUnitaire, Montants.LigneHT(l.Quantite, l.PrixUnitaire))).ToList(),
                d.TotalHT, d.TotalTVA, d.TotalTTC, d.Notes, d.Annule, d.MotifAnnulation, "", d.CreatedAt);
            var pdf = await rendu.RendreAsync(donnees, "");
            return pdf is null ? Conflit("L'entité émettrice n'est pas paramétrée.") : Results.File(pdf, "application/pdf", $"{d.Numero}.pdf");
        }).WithTags("Négoce - impressions").RequireAuthorization();

        // Bon de commande fournisseur : prix seulement pour qui voit les prix d'achat.
        app.MapGet("/api/negoce/achats/{id:guid}/pdf", async (Guid id, NegoceDbContext db, DroitsNegoce droits, IRenduPdfPiece rendu, ClaimsPrincipal user) =>
        {
            var c = await db.CommandesAchat.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var f = await db.Fournisseurs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.FournisseurId);
            var pdf = await rendu.RendreAsync(BonCommandeFournisseur(c, f, await droits.VoitPrixAchatAsync(user)));
            return pdf is null ? Conflit("L'entité émettrice n'est pas paramétrée.") : Results.File(pdf, "application/pdf", $"{c.Numero}.pdf");
        }).WithTags("Négoce - impressions").RequireAuthorization();

        // Ordre de fabrication de l'usine : la déclaration de production, son lot, ses essais et les zones servies.
        app.MapGet("/api/negoce/production/declarations/{id:guid}/pdf", async (Guid id, NegoceDbContext db, ILotsRattaches rattaches, IProjetsLookup projets, IRenduPdfPiece rendu, ClaimsPrincipal user) =>
        {
            var d = await db.DeclarationsProduction.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            // Compte limité à l'autre société : la pièce répond comme inexistante.
            if (d is null || !user.VoitEntite(d.Entite)) return Results.NotFound();
            var essais = await db.EssaisLot.AsNoTracking().Where(e => e.DeclarationId == id).OrderBy(e => e.DateEssai).ThenBy(e => e.CreatedAt).ToListAsync();
            var zones = new List<(string, string, decimal)>();
            foreach (var r in await rattaches.RattachementsAsync(id))
                zones.Add(((await projets.ProjetAsync(r.ProjetId))?.Code ?? "", r.Zone, r.Quantite));
            var pdf = await rendu.RendreAsync(OrdreFabrication(d, essais, zones));
            return pdf is null ? Conflit("L'entité émettrice n'est pas paramétrée.") : Results.File(pdf, "application/pdf", $"OF-{d.Numero}.pdf");
        }).WithTags("Négoce - impressions").RequireAuthorization();
    }

    internal static PiecePdf BonCommandeFournisseur(CommandeAchat c, Fournisseur? f, bool prix)
    {
        var adresse = string.Join(", ", new[] { f?.Adresse, f?.Ville }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var ids = string.Join(" · ", new[] { f?.Ice is null ? null : $"ICE {f.Ice}", f?.Telephone is null ? null : $"Tél. {f.Telephone}", f?.Email }.Where(x => x is not null));
        var refs = new List<KeyValuePair<string, string>>();
        if (!string.IsNullOrWhiteSpace(f?.Contact)) refs.Add(new("Contact", f.Contact));
        if (c.CessionCommandeNumero is not null) refs.Add(new("Commande du groupe", c.CessionCommandeNumero));
        refs.Add(new("Émise par", c.CreePar));
        var lignes = c.Lignes.OrderBy(l => l.CreatedAt).ToList();
        var tableau = prix
            ? new TableauPiecePdf(null, [new("Référence", 2.8), new("Désignation", 7.0), new("Quantité", 2.4, true), new("P.U. HT", 2.4, true), new("Total HT", 2.8, true)],
                lignes.Select(l => (IReadOnlyList<string>)[l.Code, l.Designation, $"{Qte(l.Quantite)} {l.Unite}", Nb(l.PrixUnitaire), Nb(Montants.LigneHT(l.Quantite, l.PrixUnitaire))]).ToList(), 4)
            : new TableauPiecePdf(null, [new("Référence", 3.2), new("Désignation", 10.6), new("Quantité", 3.6, true)],
                lignes.Select(l => (IReadOnlyList<string>)[l.Code, l.Designation, $"{Qte(l.Quantite)} {l.Unite}"]).ToList());
        TotauxPiecePdf? totaux = prix
            ? new([new("Total hors taxes (HT)", FormatFr.DH(c.TotalHT)), new($"Montant de la TVA ({Tva.Taux:0.##} %)", FormatFr.DH(c.TotalTVA))], "Total toutes taxes comprises (TTC)", FormatFr.DH(c.TotalTTC), true,
                "Arrêté le présent bon de commande à la somme de : ", c.TotalTTC)
            : new([], "Nombre de lignes", lignes.Count.ToString(), false);
        return new PiecePdf(c.Entite, c.Annule ? "BON DE COMMANDE (ANNULÉ)" : "BON DE COMMANDE", c.Numero, $"Du {Date(c.DateCommande)}", null,
            "Fournisseur", f?.Nom ?? c.FournisseurNom, adresse.Length > 0 ? adresse : null, ids.Length > 0 ? ids : null, refs, [tableau], totaux,
            Notes: c.Notes, Annulation: c.Annule ? $"Commande annulée : {c.MotifAnnulation}" : null,
            Cases: ["Pour la société : cachet et signature", "Accusé de réception du fournisseur : date, cachet et signature"]);
    }

    internal static PiecePdf OrdreFabrication(DeclarationProduction d, IReadOnlyList<EssaiLot> essais, IReadOnlyList<(string Projet, string Zone, decimal Quantite)> zones)
    {
        var detail = new List<KeyValuePair<string, string>>
        {
            new("Article", $"{d.Code} · {d.Designation}"), new("Ligne de production", d.LigneNom), new("Numéro de lot", d.NumeroLot),
            new("Quantité bonne", $"{Qte(d.QuantiteBonne)} {d.Unite}"), new("Quantité rebutée", $"{Qte(d.QuantiteRebut)} {d.Unite}"), new("Déclarée par", d.Par),
        };
        if (Production.Taux(d.QuantiteBonne, d.QuantiteRebut) is { } taux) detail.Add(new("Taux de rebut", $"{taux.ToString("0.#", Fr)} %"));
        var tableaux = new List<TableauPiecePdf>
        {
            new("Essais du laboratoire", [new("Essai", 4.4), new("Date", 2.2), new("Âge", 1.6, true), new("Valeur", 2.4, true), new("Bornes", 3.2), new("Résultat", 2.6)],
                essais.Select(e => (IReadOnlyList<string>)[e.TypeNom, Date(e.DateEssai), $"{e.AgeJours} j", e.Valeur is null ? "" : $"{Qte(e.Valeur.Value)}{(e.Unite is null ? "" : $" {e.Unite}")}",
                    e.Minimum is null && e.Maximum is null ? "" : $"{(e.Minimum is null ? "" : $"min {Qte(e.Minimum.Value)}")}{(e.Minimum is not null && e.Maximum is not null ? " · " : "")}{(e.Maximum is null ? "" : $"max {Qte(e.Maximum.Value)}")}",
                    e.Annule ? "Annulé" : e.Conforme ? "Conforme" : "Non conforme"]).ToList(), Vide: "Aucun essai enregistré sur ce lot."),
        };
        if (zones.Count > 0)
            tableaux.Add(new("Zones de projets servies par le lot", [new("Projet", 4), new("Zone", 9), new("Quantité", 3.4, true)],
                zones.Select(z => (IReadOnlyList<string>)[z.Projet, z.Zone, $"{Qte(z.Quantite)} {d.Unite}"]).ToList()));
        return new PiecePdf(d.Entite, d.Annule ? "ORDRE DE FABRICATION (ANNULÉ)" : "ORDRE DE FABRICATION", d.Numero, $"Produit le {Date(d.DateProduction)}", null,
            null, null, null, null, [], tableaux, TitreDetail: "Production", Detail: detail, Notes: d.Notes,
            Annulation: d.Annule ? $"Déclaration annulée : {d.MotifAnnulation}" : null, Cases: ["Visa de la production : nom, date et signature"]);
    }
}
