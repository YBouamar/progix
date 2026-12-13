using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Endpoints.FichesEndpoints;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// CA commercial HT réalisé, prévisions par région et décade, suivi, CA sur cinq ans et historique (/api/commercial/chiffre-affaires), lot 9a.
/// Le CA n'est plus saisi (Accroch' V1) : il est lu sur les factures et avoirs de PROGIX (<see cref="ChiffreAffaires"/>, décisions D1 et D2).
/// Seuls se saisissent le CA prévu par région et décade, et le CA d'avant PROGIX, importé une fois par client et par année (D9).
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// <list type="bullet">
/// <item>Lecture : droit « com_ca » ; un technico-commercial ne voit que le CA qui lui est attribué (réalisé, CA par client), pas les vues par région
/// ni l'historique de toute la société ; un compte limité ne voit que sa société.</item>
/// <item>Écriture (prévisions, import et retrait du CA historique) : « com_ca » en modification.</item>
/// </list>
/// </summary>
public static class ChiffreAffairesEndpoints
{
    public record LignePrevue(Guid RegionId, int Decade, decimal? Montant);
    public record SaisiePrevisions(int Annee, int Mois, string? Entite, List<LignePrevue>? Lignes);

    /// <summary>
    /// Ligne de l'aperçu ou du résultat d'un import de CA historique. Statut : a_importer, a_remplacer, deja_importe (ignorée sans « remplacer »),
    /// inconnu (client introuvable), erreur (montant, année, société du groupe).
    /// </summary>
    public record ResultatHistorique(List<int> Numeros, string? Libelle, Guid? PartenaireId, string? Client, int? Annee, decimal? Montant, string Statut,
        string? Message, string? Avertissement);

    /// <summary>Services lus par les points d'accès du CA.</summary>
    public record Services(CommercialDbContext Db, IEnumerable<IChiffreAffairesClients> Sources, IProjetsLookup Projets, ICarnetVentes Ventes,
        IPartenairesLookup Partenaires)
    {
        public ChiffreAffaires Ca => new(Db, Sources, Projets, Ventes);
    }

    public const int LignesHistoriqueMax = 5000;
    private const string MessageDirection = "Cette vue par région et par société est réservée à la direction commerciale.";

    private static DateOnly Aujourdhui => DateOnly.FromDateTime(DateTime.UtcNow);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/chiffre-affaires").WithTags("Commercial : chiffre d'affaires").RequireAuthorization().Exige(Droits.ComCa);

        // ---------- CA réalisé d'un mois : par client et décade, par commercial (avec « Non affecté »), par activité, et les pièces

        g.MapGet("/realise", async (int? annee, int? mois, string? entite, Guid? commercialId, bool? nonAffecte, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            var a = annee ?? Aujourdhui.Year;
            var m = mois ?? Aujourdhui.Month;
            if (Periode(a, m) is { } refus) return refus;
            if (Societe(user, entite, out var e) is { } refusSociete) return refusSociete;
            var debut = new DateOnly(a, m, 1);
            var lignes = ChiffreAffaires.Visibles(await s.Ca.LireAsync(debut, debut.AddMonths(1).AddDays(-1), e), user).ToList();
            if (!Perimetre.LimiteAuPortefeuille(user))
            {
                if (nonAffecte == true) lignes = lignes.Where(l => l.CommercialId is null).ToList();
                else if (commercialId is { } cid) lignes = lignes.Where(l => l.CommercialId == cid).ToList();
            }
            var noms = await NomsEquipeAsync(s.Db);
            var clients = await ClientsAsync(s, lignes.Select(l => (l.Ligne.ClientId, l.Ligne.Entite)));
            var activites = await LibellesActivitesAsync(s.Projets);
            return Results.Ok(new
            {
                annee = a, mois = m, entite = e,
                total = lignes.Sum(l => l.Montant),
                decades = Enumerable.Range(1, 3).Select(d => lignes.Where(l => l.Decade == d).Sum(l => l.Montant)),
                parCommercial = ChiffreAffaires.ParCommercial(lignes, noms).Select(t => new
                {
                    commercialId = t.CommercialId, nom = t.Nom, montant = t.Montant,
                    decades = Enumerable.Range(1, 3).Select(d => lignes.Where(l => l.CommercialId == t.CommercialId && l.Decade == d).Sum(l => l.Montant)),
                }),
                parActivite = lignes.GroupBy(l => l.Ligne.Activite).OrderByDescending(x => x.Sum(l => l.Montant))
                    .Select(x => new { activite = x.Key, libelle = activites.GetValueOrDefault(x.Key, x.Key), montant = x.Sum(l => l.Montant) }),
                clients = lignes.GroupBy(l => (l.Ligne.ClientId, l.Ligne.Entite, l.CommercialId)).Select(x =>
                {
                    var c = clients.GetValueOrDefault((x.Key.ClientId, x.Key.Entite));
                    return new
                    {
                        partenaireId = x.Key.ClientId, entite = x.Key.Entite, nom = c?.Nom ?? "", ficheId = c?.FicheId, codeClient = c?.CodeClient, region = c?.Region,
                        commercialId = x.Key.CommercialId, commercialNom = Nom(x.Key.CommercialId, x, noms),
                        decades = Enumerable.Range(1, 3).Select(d => x.Where(l => l.Decade == d).Sum(l => l.Montant)),
                        total = x.Sum(l => l.Montant),
                    };
                }).OrderByDescending(x => x.total).ThenBy(x => x.nom),
                pieces = lignes.Select(l => new
                {
                    source = l.Ligne.Source, type = l.Ligne.Type, id = l.Ligne.PieceId, numero = l.Ligne.Numero, date = l.Ligne.Date, entite = l.Ligne.Entite,
                    partenaireId = l.Ligne.ClientId, client = clients.GetValueOrDefault((l.Ligne.ClientId, l.Ligne.Entite))?.Nom, projetId = l.Ligne.ProjetId,
                    commandeVenteId = l.Ligne.CommandeVenteId, activite = l.Ligne.Activite, decade = l.Decade, montantHT = l.Montant,
                    commercialId = l.CommercialId, commercialNom = l.CommercialId is { } id ? noms.GetValueOrDefault(id) ?? l.CommercialNom : ChiffreAffaires.LibelleNonAffecte,
                    origine = l.Origine, affaireId = l.AffaireId,
                }),
            });
        });

        // ---------- CA prévu par région et décade (saisi)

        g.MapGet("/previsions", async (int? annee, int? mois, string? entite, CommercialDbContext db, ClaimsPrincipal user) =>
        {
            var a = annee ?? Aujourdhui.Year;
            var m = mois ?? Aujourdhui.Month;
            if (Periode(a, m) is { } refus) return refus;
            if (Societe(user, entite, out var e) is { } refusSociete) return refusSociete;
            var prevus = await db.CaPrevus.AsNoTracking().Where(p => p.Annee == a && p.Mois == m && (e == null || p.Entite == e)).ToListAsync();
            var regions = await db.Regions.AsNoTracking().OrderBy(r => r.Ordre).ThenBy(r => r.Nom).ToListAsync();
            return Results.Ok(new
            {
                annee = a, mois = m, entite = e,
                // Sans société choisie, les deux sociétés s'additionnent : lecture seule (le CA prévu se saisit par société).
                modifiable = e is not null && user.Peut(Droits.ComCa, Droits.Modification),
                regions = regions.Where(r => r.Actif || prevus.Any(p => p.RegionId == r.Id)).Select(r => new
                {
                    id = r.Id, nom = r.Nom, actif = r.Actif,
                    // Case vide (rien de saisi) : null, pour la distinguer d'un zéro.
                    decades = Enumerable.Range(1, 3).Select(d => prevus.Where(p => p.RegionId == r.Id && p.Decade == d).ToList())
                        .Select(x => x.Count == 0 ? (decimal?)null : x.Sum(p => p.Montant)),
                }),
                total = prevus.Sum(p => p.Montant),
            });
        }).Exige(u => !Perimetre.LimiteAuPortefeuille(u), MessageDirection);

        g.MapPut("/previsions", async (SaisiePrevisions saisie, CommercialDbContext db, ClaimsPrincipal user) =>
        {
            if (Periode(saisie.Annee, saisie.Mois) is { } refus) return refus;
            if (Net(saisie.Entite) is not { } e || !Entites.Labels.ContainsKey(e)) return Conflit("Choisissez la société du CA prévu.");
            if (user.RefusPiece(e) is { } refusSociete) return refusSociete;
            var lignes = saisie.Lignes ?? [];
            if (lignes.Any(l => l.Decade is < 1 or > 3)) return Conflit("La décade vaut 1, 2 ou 3.");
            if (lignes.Any(l => l.Montant < 0)) return Conflit("Un CA prévu ne peut pas être négatif.");
            if (lignes.GroupBy(l => (l.RegionId, l.Decade)).Any(x => x.Count() > 1)) return Conflit("Une région et une décade ne se saisissent qu'une fois.");
            var regionIds = lignes.Select(l => l.RegionId).Distinct().ToList();
            var regions = await db.Regions.Where(r => regionIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
            if (regions.Count != regionIds.Count) return Conflit("Région commerciale inconnue.");
            var existants = await db.CaPrevus.Where(p => p.Annee == saisie.Annee && p.Mois == saisie.Mois && p.Entite == e && regionIds.Contains(p.RegionId)).ToListAsync();
            foreach (var l in lignes)
            {
                var p = existants.FirstOrDefault(x => x.RegionId == l.RegionId && x.Decade == l.Decade);
                if (l.Montant is null or 0)
                {
                    if (p is not null) db.CaPrevus.Remove(p);
                    continue;
                }
                // Une région désactivée garde ses prévisions mais n'en reçoit pas de nouvelles.
                if (p is null && !regions[l.RegionId].Actif) return Conflit($"La région {regions[l.RegionId].Nom} est désactivée.");
                if (p is null) db.CaPrevus.Add(new CaPrevu { RegionId = l.RegionId, Entite = e, Annee = saisie.Annee, Mois = saisie.Mois, Decade = l.Decade, Montant = l.Montant.Value });
                else { p.Montant = l.Montant.Value; p.UpdatedAt = DateTime.UtcNow; }
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "Prévisions enregistrées." });
        }).Exige(Droits.ComCa, Droits.Modification).Exige(u => !Perimetre.LimiteAuPortefeuille(u), MessageDirection);

        // ---------- Suivi réalisé, prévu et écart par région et décade, cumuls du mois et de l'année

        g.MapGet("/suivi", async (int? annee, int? mois, string? entite, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            var a = annee ?? Aujourdhui.Year;
            var m = mois ?? Aujourdhui.Month;
            if (Periode(a, m) is { } refus) return refus;
            if (Societe(user, entite, out var e) is { } refusSociete) return refusSociete;
            var lignes = ChiffreAffaires.Visibles(await s.Ca.LireAsync(new DateOnly(a, 1, 1), new DateOnly(a, m, 1).AddMonths(1).AddDays(-1), e), user).ToList();
            var clients = await ClientsAsync(s, lignes.Select(l => (l.Ligne.ClientId, l.Ligne.Entite)));
            var reels = lignes.Select(l => new ReelRegion(clients.GetValueOrDefault((l.Ligne.ClientId, l.Ligne.Entite))?.RegionId, l.Ligne.Date.Month, l.Decade, l.Montant)).ToList();
            var prevus = await s.Db.CaPrevus.AsNoTracking().Where(p => p.Annee == a && p.Mois <= m && (e == null || p.Entite == e))
                .Select(p => new PrevuRegion(p.RegionId, p.Mois, p.Decade, p.Montant)).ToListAsync();
            var regions = (await s.Db.Regions.AsNoTracking().OrderBy(r => r.Ordre).ThenBy(r => r.Nom).ToListAsync())
                .Where(r => r.Actif || prevus.Any(p => p.RegionId == r.Id) || reels.Any(x => x.RegionId == r.Id)).Select(r => (r.Id, r.Nom)).ToList();
            var suivi = ChiffreAffaires.Suivi(a, m, regions, reels, prevus, Aujourdhui);
            return Results.Ok(new
            {
                annee = a, mois = m, entite = e,
                colonnes = new[] { "1re décade", "2e décade", "3e décade", "Cumul du mois", $"Cumul {a}" },
                lignes = suivi.Select(l => new
                {
                    regionId = l.RegionId, nom = l.Nom, total = l.Total,
                    cellules = l.Cellules.Select(c => new { reel = c.Reel, prevu = c.Prevu, ecart = c.Ecart, aVenir = c.AVenir }),
                }),
            });
        }).Exige(u => !Perimetre.LimiteAuPortefeuille(u), MessageDirection);

        // ---------- CA par client sur cinq ans (factures de PROGIX et CA historique), et son export Excel

        g.MapGet("/annuel", async (int? annee, string? entite, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (Societe(user, entite, out var e) is { } refusSociete) return refusSociete;
            var fin = annee ?? Aujourdhui.Year;
            if (fin is < 2000 or > 2100) return Conflit("Année invalide.");
            var t = await AnnuelAsync(s, user, e, fin);
            return Results.Ok(new
            {
                entite = e, annees = t.Annees, totaux = t.Totaux, totauxHistorique = t.TotauxHistorique,
                lignes = t.Lignes.Select(l => new
                {
                    partenaireId = l.PartenaireId, entite = l.Entite, nom = l.Nom, ficheId = l.FicheId, codeClient = l.CodeClient, region = l.Region,
                    commercialId = l.CommercialId, commercialNom = l.CommercialNom, montants = l.Montants, historique = l.Historique, evolution = l.Evolution,
                }),
            });
        });

        g.MapGet("/export.xlsx", async (int? annee, string? entite, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (Societe(user, entite, out var e) is { } refusSociete) return refusSociete;
            var fin = annee ?? Aujourdhui.Year;
            if (fin is < 2000 or > 2100) return Conflit("Année invalide.");
            var t = await AnnuelAsync(s, user, e, fin);
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("CA par client");
            string[] entetes = ["Code client", "Client", "Société", "Région commerciale", "Commercial", .. t.Annees.Select(x => $"CA commercial HT {x}"), "Évolution (%)"];
            for (var c = 0; c < entetes.Length; c++) ws.Cell(1, c + 1).Value = entetes[c];
            var r = 2;
            foreach (var l in t.Lignes)
            {
                ws.Cell(r, 1).Value = l.CodeClient ?? "";
                ws.Cell(r, 2).Value = l.Nom;
                ws.Cell(r, 3).Value = Entites.Labels.GetValueOrDefault(l.Entite, l.Entite);
                ws.Cell(r, 4).Value = l.Region ?? "";
                ws.Cell(r, 5).Value = l.CommercialNom ?? "";
                for (var i = 0; i < t.Annees.Count; i++) ws.Cell(r, 6 + i).Value = l.Montants[i];
                if (l.Evolution is { } evo) ws.Cell(r, 6 + t.Annees.Count).Value = evo;
                r++;
            }
            ws.Cell(r, 2).Value = "Total";
            for (var i = 0; i < t.Annees.Count; i++) ws.Cell(r, 6 + i).Value = t.Totaux[i];
            ws.Row(1).Style.Font.Bold = true;
            ws.Row(r).Style.Font.Bold = true;
            ws.Range(2, 6, r, 5 + t.Annees.Count).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(r + 2, 1).Value = "CA commercial HT : factures moins avoirs (avoir à sa date), post-tension et ventes directes, cessions exclues, plus le CA historique importé d'avant PROGIX.";
            ws.Columns(1, 5 + t.Annees.Count).AdjustToContents();
            using var flux = new MemoryStream();
            wb.SaveAs(flux);
            return Results.File(flux.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"ca-commercial-par-client-{fin}.xlsx");
        });

        // ---------- CA historique d'avant PROGIX (D9) : liste, import unique (aperçu puis confirmation), trame, retrait d'une ligne

        g.MapGet("/historique", async (string? entite, int? annee, CommercialDbContext db, IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            if (Societe(user, entite, out var e) is { } refusSociete) return refusSociete;
            var lignes = await db.CaHistoriques.AsNoTracking().Where(h => (e == null || h.Entite == e) && (annee == null || h.Annee == annee))
                .OrderByDescending(h => h.Annee).ToListAsync();
            var noms = await partenaires.NomsAsync(lignes.Select(l => l.PartenaireId).Distinct());
            return Results.Ok(new
            {
                entite = e, total = lignes.Sum(l => l.Montant),
                annees = lignes.GroupBy(l => l.Annee).OrderByDescending(x => x.Key).Select(x => new { annee = x.Key, montant = x.Sum(l => l.Montant), clients = x.Count() }),
                lignes = lignes.Select(l => new
                {
                    id = l.Id, partenaireId = l.PartenaireId, nom = noms.GetValueOrDefault(l.PartenaireId, ""), entite = l.Entite, annee = l.Annee, montant = l.Montant,
                    importePar = l.ImportePar, importeLe = l.CreatedAt,
                }).OrderByDescending(l => l.annee).ThenBy(l => l.nom),
            });
        }).Exige(u => !Perimetre.LimiteAuPortefeuille(u), MessageDirection);

        g.MapGet("/historique/trame.xlsx", () =>
            Results.File(ChiffreAffaires.TrameHistorique(Aujourdhui.Year - 1), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "trame-ca-historique.xlsx"))
            .Exige(Droits.ComCa, Droits.Modification);

        // confirmer absent ou faux : aperçu seul. Vrai : enregistrement des lignes « à importer » (et « à remplacer » avec remplacer).
        g.MapPost("/historique", async (IFormFile fichier, [FromForm] string? entite, [FromForm] bool? confirmer, [FromForm] bool? remplacer,
            [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (fichier.Length == 0) return Conflit("Le fichier est vide.");
            if (fichier.Length > ImportProspects.TailleMax) return Conflit("Fichier trop volumineux (5 Mo au plus).");
            var societe = Net(entite) ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(societe)) return Conflit("Société inconnue.");
            if (user.RefusPiece(societe) is { } refus) return refus;

            IReadOnlyList<LigneHistoriqueLue> lues;
            try
            {
                using var flux = new MemoryStream();
                await fichier.CopyToAsync(flux);
                lues = ChiffreAffaires.LireHistorique(ImportProspects.Tableau(flux.ToArray(), fichier.FileName), Aujourdhui.Year);
            }
            catch (ImportProspects.ErreurImport ex) { return Conflit(ex.Message); }
            catch (ChiffreAffaires.ErreurImportCa ex) { return Conflit(ex.Message); }
            if (lues.Count == 0) return Conflit("Aucun montant trouvé sous l'en-tête.");
            if (lues.Count > LignesHistoriqueMax) return Conflit($"Le fichier contient {lues.Count} montants : {LignesHistoriqueMax} au plus par import.");

            var clients = await ClientsHistoriqueAsync(s, societe, lues);
            var groupe = new HashSet<Guid>();
            foreach (var soc in Entites.Labels.Keys) if (await s.Partenaires.FicheGroupeAsync(soc) is { } f) groupe.Add(f.Id);

            // Lignes reconnues, additionnées par client et année (un client peut figurer sur plusieurs lignes du fichier).
            var resultats = new List<ResultatHistorique>();
            var reconnues = new List<(LigneHistoriqueLue Ligne, Guid Client)>();
            foreach (var l in lues)
            {
                var libelle = l.Code is null ? l.Nom : l.Nom is null ? l.Code : $"{l.Code} {l.Nom}";
                if (l.Erreur is not null) { resultats.Add(Resultat(l, libelle, null, "erreur", l.Erreur)); continue; }
                if (!clients.TryGetValue(l, out var client))
                { resultats.Add(Resultat(l, libelle, null, "inconnu", "Client introuvable dans PROGIX (code client de la société ou nom exact).")); continue; }
                if (groupe.Contains(client))
                { resultats.Add(Resultat(l, libelle, client, "erreur", "Société du groupe : les ventes entre BECOMAR et AFRICA PT sont exclues du CA commercial.")); continue; }
                reconnues.Add((l, client));
            }
            var cumuls = reconnues.GroupBy(x => (x.Client, x.Ligne.Annee!.Value)).ToList();
            var ids = cumuls.Select(x => x.Key.Client).Distinct().ToList();
            var existants = await s.Db.CaHistoriques.Where(h => h.Entite == societe && ids.Contains(h.PartenaireId)).ToListAsync();
            var noms = await s.Partenaires.NomsAsync(ids);
            // CA déjà facturé dans PROGIX la même année : les deux s'additionneraient au CA par client, l'aperçu le signale.
            var avecPROGIX = new HashSet<(Guid, int)>();
            if (cumuls.Count > 0)
            {
                var min = cumuls.Min(x => x.Key.Item2);
                var max = cumuls.Max(x => x.Key.Item2);
                foreach (var src in s.Sources)
                    foreach (var l in await src.LignesAsync(new DateOnly(min, 1, 1), new DateOnly(max, 12, 31), societe))
                        avecPROGIX.Add((l.ClientId, l.Date.Year));
            }
            int aImporter = 0, aRemplacer = 0, deja = 0;
            var aEcrire = new List<(Guid Client, int Annee, decimal Montant, CaHistorique? Existant)>();
            foreach (var c in cumuls)
            {
                var (client, an) = c.Key;
                var montant = c.Sum(x => x.Ligne.Montant!.Value);
                var existant = existants.FirstOrDefault(h => h.PartenaireId == client && h.Annee == an);
                string statut;
                if (existant is null) { statut = "a_importer"; aImporter++; aEcrire.Add((client, an, montant, null)); }
                else if (remplacer == true) { statut = "a_remplacer"; aRemplacer++; aEcrire.Add((client, an, montant, existant)); }
                else { statut = "deja_importe"; deja++; }
                resultats.Add(new ResultatHistorique(c.Select(x => x.Ligne.Numero).ToList(), c.First().Ligne.Nom ?? c.First().Ligne.Code, client,
                    noms.GetValueOrDefault(client, ""), an, montant, statut,
                    statut == "deja_importe" ? $"Déjà importé pour {existant!.Montant:N2} DH : ignoré (cocher « remplacer » pour corriger)." : null,
                    avecPROGIX.Contains((client, an)) ? "PROGIX a déjà du CA facturé cette année pour ce client : les deux s'additionnent au CA par client." : null));
            }

            var importes = 0;
            if (confirmer == true && aEcrire.Count > 0)
            {
                var par = user.UserName();
                foreach (var (client, an, montant, existant) in aEcrire)
                {
                    if (existant is null) s.Db.CaHistoriques.Add(new CaHistorique { PartenaireId = client, Entite = societe, Annee = an, Montant = montant, ImportePar = par });
                    else { existant.Montant = montant; existant.ImportePar = par; existant.UpdatedAt = DateTime.UtcNow; }
                }
                await s.Db.SaveChangesAsync();
                importes = aEcrire.Count;
            }
            return Results.Ok(new
            {
                entite = societe, confirme = confirmer == true, importes, aImporter, aRemplacer, dejaImportes = deja,
                inconnus = resultats.Count(r => r.Statut == "inconnu"), erreurs = resultats.Count(r => r.Statut == "erreur"),
                lignes = resultats,
            });
        }).Exige(Droits.ComCa, Droits.Modification).Exige(u => !Perimetre.LimiteAuPortefeuille(u), MessageDirection).DisableAntiforgery();

        g.MapDelete("/historique/{id:guid}", async (Guid id, CommercialDbContext db, ClaimsPrincipal user) =>
        {
            var h = await db.CaHistoriques.FirstOrDefaultAsync(x => x.Id == id);
            if (h is null || !user.VoitEntite(h.Entite)) return Results.NotFound();
            db.CaHistoriques.Remove(h);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Exige(Droits.ComCa, Droits.Modification).Exige(u => !Perimetre.LimiteAuPortefeuille(u), MessageDirection);
    }

    // ---------- Aides

    private static ResultatHistorique Resultat(LigneHistoriqueLue l, string? libelle, Guid? client, string statut, string message) =>
        new([l.Numero], libelle, client, null, l.Annee, l.Montant, statut, message, null);

    private static IResult? Periode(int annee, int mois) =>
        annee is < 2000 or > 2100 || mois is < 1 or > 12 ? Conflit("Période invalide.") : null;

    /// <summary>Société lue : celle du compte limité, sinon celle demandée (nulle : les deux).</summary>
    internal static IResult? Societe(ClaimsPrincipal user, string? entite, out string? e)
    {
        e = user.FiltreEntite(Net(entite));
        return e is not null && !Entites.Labels.ContainsKey(e) ? Conflit("Société inconnue.") : null;
    }

    /// <summary>Noms de l'équipe commerciale (paramètres) : ils priment sur le nom porté par la pièce.</summary>
    internal static async Task<IReadOnlyDictionary<Guid, string>> NomsEquipeAsync(CommercialDbContext db) =>
        await db.Equipe.AsNoTracking().ToDictionaryAsync(m => m.UserId, m => m.Nom);

    private static string Nom(Guid? id, IEnumerable<LigneAttribuee> lignes, IReadOnlyDictionary<Guid, string> noms) =>
        id is { } i ? noms.GetValueOrDefault(i) ?? lignes.Select(l => l.CommercialNom).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "" : ChiffreAffaires.LibelleNonAffecte;

    /// <summary>Libellés des activités (Paramétrage), plus « Ventes directes ».</summary>
    private static async Task<IReadOnlyDictionary<string, string>> LibellesActivitesAsync(IProjetsLookup projets)
    {
        var d = (await projets.ActivitesAsync()).ToDictionary(a => a.Code, a => a.Libelle);
        d[ChiffreAffaires.ActiviteVenteDirecte] = "Ventes directes";
        d.TryAdd("post_tension", "Post-tension");
        return d;
    }

    /// <summary>Client vu chez une société : nom, fiche commerciale, code client, région commerciale et titulaire actuels.</summary>
    internal sealed record ClientSociete(string Nom, Guid? FicheId, string? CodeClient, Guid? RegionId, string? Region, Guid? CommercialId, string? CommercialNom);

    internal static async Task<IReadOnlyDictionary<(Guid, string), ClientSociete>> ClientsAsync(Services s, IEnumerable<(Guid Client, string Entite)> cles)
    {
        var liste = cles.Distinct().ToList();
        var ids = liste.Select(c => c.Client).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<(Guid, string), ClientSociete>();
        var noms = await s.Partenaires.NomsAsync(ids);
        var fiches = await s.Db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null && ids.Contains(f.PartenaireId.Value))
            .Select(f => new { f.Id, Partenaire = f.PartenaireId!.Value, f.RaisonSociale }).ToListAsync();
        var ficheIds = fiches.Select(f => f.Id).ToList();
        var conditions = await s.Db.Conditions.AsNoTracking().Where(c => ficheIds.Contains(c.FicheId)).ToListAsync();
        var regions = await s.Db.Regions.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Nom);
        var resultat = new Dictionary<(Guid, string), ClientSociete>();
        foreach (var (client, entite) in liste)
        {
            var f = fiches.FirstOrDefault(x => x.Partenaire == client);
            var c = f is null ? null : conditions.FirstOrDefault(x => x.FicheId == f.Id && x.Entite == entite);
            resultat[(client, entite)] = new ClientSociete(noms.GetValueOrDefault(client) ?? f?.RaisonSociale ?? "", f?.Id, c?.CodeClient, c?.RegionId,
                c?.RegionId is { } r ? regions.GetValueOrDefault(r) : null, c?.CommercialId, c?.CommercialNom);
        }
        return resultat;
    }

    /// <summary>Ligne du CA par client sur cinq ans : montants par année (factures de PROGIX plus historique), dont historique, évolution de la dernière année.</summary>
    internal sealed record LigneAnnuelle(Guid PartenaireId, string Entite, string Nom, Guid? FicheId, string? CodeClient, string? Region, Guid? CommercialId,
        string? CommercialNom, decimal[] Montants, decimal[] Historique, decimal? Evolution);

    internal sealed record Annuel(IReadOnlyList<int> Annees, decimal[] Totaux, decimal[] TotauxHistorique, IReadOnlyList<LigneAnnuelle> Lignes);

    /// <summary>
    /// CA par client et par société sur les cinq années finissant à <paramref name="fin"/> (règle d'Accroch'). Le CA d'une année = CA commercial HT
    /// lu sur les pièces de PROGIX plus le CA historique importé (D9). Technico-commercial : son CA attribué, et l'historique des clients
    /// dont il est titulaire chez la société. Évolution = dernière année ÷ année précédente − 1, nulle sans CA l'année précédente.
    /// </summary>
    internal static async Task<Annuel> AnnuelAsync(Services s, ClaimsPrincipal user, string? e, int fin)
    {
        var annees = Enumerable.Range(fin - 4, 5).ToList();
        var lignes = ChiffreAffaires.Visibles(await s.Ca.LireAsync(new DateOnly(fin - 4, 1, 1), new DateOnly(fin, 12, 31), e), user).ToList();
        var historique = await s.Db.CaHistoriques.AsNoTracking().Where(h => h.Annee >= fin - 4 && h.Annee <= fin && (e == null || h.Entite == e)).ToListAsync();
        if (Perimetre.LimiteAuPortefeuille(user))
        {
            var moi = user.UserId();
            var portefeuille = await s.Db.Conditions.AsNoTracking().Where(c => c.CommercialId == moi)
                .Join(s.Db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null), c => c.FicheId, f => f.Id, (c, f) => new { Client = f.PartenaireId!.Value, c.Entite })
                .ToListAsync();
            historique = historique.Where(h => portefeuille.Any(p => p.Client == h.PartenaireId && p.Entite == h.Entite)).ToList();
        }
        if (user.EntiteImposee() is { } imposee) historique = historique.Where(h => h.Entite == imposee).ToList();

        var cles = lignes.Select(l => (l.Ligne.ClientId, l.Ligne.Entite)).Concat(historique.Select(h => (h.PartenaireId, h.Entite))).Distinct().ToList();
        var clients = await ClientsAsync(s, cles);
        var resultat = cles.Select(k =>
        {
            var hist = annees.Select(a => historique.Where(h => h.PartenaireId == k.Item1 && h.Entite == k.Item2 && h.Annee == a).Sum(h => h.Montant)).ToArray();
            var montants = annees.Select((a, i) => lignes.Where(l => l.Ligne.ClientId == k.Item1 && l.Ligne.Entite == k.Item2 && l.Ligne.Date.Year == a).Sum(l => l.Montant) + hist[i]).ToArray();
            var c = clients[k];
            decimal? evolution = montants[3] == 0 ? null : Math.Round((montants[4] / montants[3] - 1) * 100, 1);
            return new LigneAnnuelle(k.Item1, k.Item2, c.Nom, c.FicheId, c.CodeClient, c.Region, c.CommercialId, c.CommercialNom, montants, hist, evolution);
        }).Where(l => l.Montants.Any(m => m != 0)).OrderBy(l => l.Nom).ThenBy(l => l.Entite).ToList();
        return new Annuel(annees, annees.Select((_, i) => resultat.Sum(l => l.Montants[i])).ToArray(), annees.Select((_, i) => resultat.Sum(l => l.Historique[i])).ToArray(), resultat);
    }

    /// <summary>
    /// Client de chaque ligne du fichier, chez la société : par code client (conditions de la société), sinon par nom exact (nom normalisé d'une
    /// fiche rattachée, puis d'un partenaire). Un nom porté par plusieurs clients n'est pas reconnu.
    /// </summary>
    private static async Task<Dictionary<LigneHistoriqueLue, Guid>> ClientsHistoriqueAsync(Services s, string societe, IReadOnlyList<LigneHistoriqueLue> lues)
    {
        var parCode = (await s.Db.Conditions.AsNoTracking().Where(c => c.Entite == societe && c.CodeClient != null)
                .Join(s.Db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null), c => c.FicheId, f => f.Id, (c, f) => new { c.CodeClient, Client = f.PartenaireId!.Value })
                .ToListAsync())
            .GroupBy(x => ImportProspects.Normaliser(x.CodeClient)).Where(x => x.Select(y => y.Client).Distinct().Count() == 1)
            .ToDictionary(x => x.Key, x => x.First().Client);
        var parNom = (await s.Db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null).Select(f => new { f.CleDoublon, Client = f.PartenaireId!.Value }).ToListAsync())
            .GroupBy(x => x.CleDoublon).Where(x => x.Select(y => y.Client).Distinct().Count() == 1)
            .ToDictionary(x => x.Key, x => x.First().Client);

        var resultat = new Dictionary<LigneHistoriqueLue, Guid>();
        var cherches = new Dictionary<string, Guid?>();
        foreach (var l in lues.Where(x => x.Erreur is null))
        {
            if (l.Code is { } code && parCode.TryGetValue(ImportProspects.Normaliser(code), out var c)) { resultat[l] = c; continue; }
            if (l.Nom is not { } nom) continue;
            var cle = Fiches.Cle(nom);
            if (parNom.TryGetValue(cle, out var f)) { resultat[l] = f; continue; }
            if (!cherches.TryGetValue(cle, out var trouve))
            {
                var candidats = await s.Partenaires.RechercherAsync(nom);
                var noms = await s.Partenaires.NomsAsync(candidats);
                var exacts = noms.Where(n => Fiches.Cle(n.Value) == cle).Select(n => n.Key).Distinct().ToList();
                trouve = exacts.Count == 1 ? exacts[0] : null;
                cherches[cle] = trouve;
            }
            if (trouve is { } p) resultat[l] = p;
        }
        return resultat;
    }
}
