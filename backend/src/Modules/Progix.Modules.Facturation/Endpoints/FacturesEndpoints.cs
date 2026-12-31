using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

public record FactureInput(Guid ProjetId, string Type, List<Guid>? BonIds, Guid? DevisId, decimal? AcomptePct, DateOnly DateFacture, DateOnly Echeance, string? ModeReglement = null, decimal? AcompteTTC = null,
    List<ReajustementInput>? Reajustements = null);

/// <summary>Numéro définitif d'une facture ou d'un avoir émis sans numéro, saisi à la main (société à numérotation manuelle) ; absent pour les autres.</summary>
public record NumeroInput(string? Numero);

public static class FacturesEndpoints
{
    public const decimal TauxTva = 20m;

    /// <summary>Délai légal de paiement : l'échéance tombe moins de 90 jours après la date de facture.</summary>
    public const int DelaiMaxJours = 90;

    private static DateOnly Aujourdhui => HeureMaroc.Aujourdhui;
    internal static string Statut(Facture f) =>
        f.Annulee ? "annulee" : f.Reste <= 0 ? "payee" : f.Echeance < Aujourdhui ? "retard" : f.Regle > 0 ? "partielle" : "impayee";
    private static readonly Dictionary<string, string> Statuts = new()
    {
        ["impayee"] = "Impayée", ["partielle"] = "Partielle", ["retard"] = "En retard", ["payee"] = "Payée", ["annulee"] = "Annulée",
    };

    internal static string LibelleStatut(string statut) => Statuts.GetValueOrDefault(statut, statut);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/factures").WithTags("Facturation").RequireAuthorization(Policies.Commercial);

        g.MapGet("/", async (FacturationDbContext db, string? statut, Guid? projetId, int? annee, string? q, int page = 1, int pageSize = 20) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = db.Factures.AsNoTracking().Include(f => f.Avoirs).AsQueryable();
            if (projetId is Guid pid) query = query.Where(f => f.ProjetId == pid);
            if (annee is int a) query = query.Where(f => f.DateFacture >= new DateOnly(a, 1, 1) && f.DateFacture <= new DateOnly(a, 12, 31));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                query = query.Where(f => EF.Functions.ILike(f.Numero, like) || (f.ReferenceInterne != null && EF.Functions.ILike(f.ReferenceInterne, like)) || EF.Functions.ILike(f.ProjetLibelle, like)
                    || EF.Functions.ILike(f.ProjetCode, like) || EF.Functions.ILike(f.ClientNom, like));
            }
            var toutes = await query.OrderByDescending(f => f.DateFacture).ThenByDescending(f => f.Numero).ToListAsync();
            await db.ImputerAsync(toutes);
            var filtrees = string.IsNullOrEmpty(statut) ? toutes : toutes.Where(f => Statut(f) == statut).ToList();
            var manuelles = await SocietesManuellesAsync(db);
            return Results.Ok(new
            {
                indicateurs = new
                {
                    facture = toutes.Sum(f => f.Du), encaisse = toutes.Sum(f => f.Regle), reste = toutes.Sum(f => Math.Max(0, f.Reste)),
                    retard = toutes.Where(f => Statut(f) == "retard").Sum(f => f.Reste),
                },
                compteurs = Statuts.Select(s => new { statut = s.Key, label = s.Value, nb = toutes.Count(f => Statut(f) == s.Key) }),
                items = filtrees.Skip((page - 1) * pageSize).Take(pageSize).Select(f => Dto(f, false, numerotationManuelle: manuelles.Contains(f.Entite))),
                total = filtrees.Count, page, pageSize,
            });
        });

        g.MapGet("/{id:guid}", async (Guid id, FacturationDbContext db) =>
        {
            var f = await db.Factures.AsNoTracking().Include(x => x.Lignes).Include(x => x.Avoirs).Include(x => x.Reajustements).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            await db.ImputerAsync([f]);
            return await ReponseAsync(db, f);
        });

        // Situation financière du projet. Reste dû = commandé (devis validés, TTC) moins avoirs moins encaissé.
        // Le reste par facture (facturé moins avoirs moins réglé par imputation) reste affiché à côté, comme le reste à facturer.
        g.MapGet("/situation", async (Guid projetId, FacturationDbContext db, IDevisLookup devis) =>
        {
            var commande = (await devis.ValidesAsync(projetId)).Sum(d => d.TotalTTC);
            var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs).Where(f => f.ProjetId == projetId).ToListAsync();
            var encaissements = await db.Encaissements.AsNoTracking().Where(e => e.ProjetId == projetId && !e.Annule).ToListAsync();
            Imputation.Imputer(factures, encaissements, Aujourdhui);
            // Même calcul que les états de synthèse (SituationFinanciere).
            var s = SituationFinanciere.Calculer(projetId, commande, factures, encaissements, Aujourdhui);
            return Results.Ok(new
            {
                commande, facture = s.FactureTTC, avoirs = s.AvoirsTTC, encaisse = s.EncaisseTTC, effetsEnAttente = s.EffetsEnAttente,
                resteDu = s.ResteDu, resteAFacturer = s.ResteAFacturer, resteSurFactures = s.ResteSurFactures,
            });
        });

        // Tout ce qu'il faut pour préparer une facture : client, devis validés, bons non facturés chiffrés, acomptes déjà émis.
        g.MapGet("/preparation", async (Guid projetId, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IDevisLookup devis) =>
        {
            var ctx = await Contexte(projetId, db, projets, partenaires, devis);
            if (ctx is null) return Results.NotFound();
            return Results.Ok(new
            {
                projetId, code = ctx.Projet.Code, libelle = ctx.Projet.Libelle, entite = ctx.Projet.Entite,
                client = ctx.Client.Nom, clientIdentifiants = ctx.Client.Identifiants, exonereTva = ctx.Client.ExonereTva,
                refus = Refus(ctx), tauxTva = ctx.Client.ExonereTva ? 0 : TauxTva, delaiMaxJours = DelaiMaxJours,
                sansNumero = await db.Entites.AsNoTracking().AnyAsync(e => e.Code == ctx.Projet.Entite && e.FacturesSansNumero),
                typesReajustement = TypesReajustement.Libelles.Select(t => new { code = t.Key, libelle = t.Value }),
                devis = ctx.Devis.Select(d => new { id = d.Id, numero = d.Numero, version = d.Version, netHT = d.NetHT, acompteDejaFacture = ctx.AcomptePct(d.Id) }),
                bons = ctx.Bons.Select(b =>
                {
                    var lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => Chiffrer(ctx, l)).ToList();
                    return new
                    {
                        // Surface du bon (exécution), facturée par défaut (2026-12-17) ; surface des dalles à côté, pour montrer l'écart.
                        id = b.Id, numero = b.Numero, dateLivraison = b.DateLivraison, surface = b.SurfaceAffichee, surfaceDalle = b.Surface, parPoutres = b.ParPoutres,
                        facturable = lignes.All(l => l.Prix != null),
                        totalHT = lignes.Sum(l => l.Montant), acompte = lignes.Sum(l => l.Acompte),
                        // Le pourcentage d'acompte permet à l'écran de recalculer l'aperçu d'une ligne réajustée.
                        lignes = lignes.Select(l => new
                        {
                            dalleId = l.Ligne.DalleId, reference = l.Ligne.Reference, emplacement = l.Ligne.Emplacement, surface = l.Quantite,
                            surfaceDalle = l.Ligne.Surface, ecartDalle = l.AuForfait ? 0 : SurfaceFacturation.EcartDalle(l.Ligne), prixM2 = l.Prix, montantHT = l.Montant, acomptePct = l.AcomptePct,
                            auForfait = l.AuForfait,
                        }),
                    };
                }),
            });
        });

        g.MapPost("/", async (FactureInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IDevisLookup devis, ClaimsPrincipal user) =>
        {
            var ctx = await Contexte(input.ProjetId, db, projets, partenaires, devis);
            if (ctx is null) return Results.NotFound();
            if (Refus(ctx) is { } refus) return Conflit(refus);
            if (input.Echeance < input.DateFacture) return Conflit("L'échéance ne peut pas précéder la date de facture.");
            if (input.Echeance.DayNumber - input.DateFacture.DayNumber >= DelaiMaxJours)
                return Conflit($"Délai légal : l'échéance doit tomber moins de {DelaiMaxJours} jours après la date de facture.");

            if (!string.IsNullOrEmpty(input.ModeReglement) && !ModesPaiement.Libelles.ContainsKey(input.ModeReglement)) return Conflit("Mode de règlement inconnu.");
            var f = new Facture
            {
                ModeReglement = string.IsNullOrEmpty(input.ModeReglement) ? ModesPaiement.Virement : input.ModeReglement,
                Entite = ctx.Projet.Entite, Type = input.Type, ProjetId = ctx.Projet.Id, ProjetCode = ctx.Projet.Code, ProjetLibelle = ctx.Projet.Libelle,
                ClientId = ctx.Client.Id, ClientNom = ctx.Client.Nom, ClientIdentifiants = ctx.Client.Identifiants, ClientAdresse = ctx.Client.Adresse,
                DateFacture = input.DateFacture, Echeance = input.Echeance, EmisPar = user.UserName(), TauxTva = ctx.Client.ExonereTva ? 0 : TauxTva,
            };
            var bons = new List<BonLivraison>();

            // Une facture se crée uniquement à partir de bons de livraison : plus de facture d'acompte.
            // Les acomptes déjà facturés restent déduits au prorata des factures de livraison (Chiffrer).
            if (input.Type == TypesFacture.Acompte)
                return Conflit("Une facture s'établit uniquement à partir d'un bon de livraison. Le paiement à la signature se saisit dans les paiements du projet, sur les dalles.");
            if (input.Type == TypesFacture.Livraison)
            {
                var ids = (input.BonIds ?? []).Distinct().ToList();
                if (ids.Count == 0) return Conflit("Sélectionnez au moins un bon de livraison.");
                bons = await db.BonsLivraison.Include(b => b.Lignes).Where(b => ids.Contains(b.Id) && b.ProjetId == ctx.Projet.Id).OrderBy(b => b.DateLivraison).ThenBy(b => b.Numero).ToListAsync();
                if (bons.Count != ids.Count) return Conflit("Un bon de livraison sélectionné n'appartient pas à ce projet.");
                if (bons.Any(b => b.FactureId != null)) return Conflit("Un bon de livraison sélectionné est déjà facturé.");
                var lignesBons = bons.SelectMany(b => b.Lignes.OrderBy(x => x.Ordre)).ToList();
                if (Reajustements.Verifier(input.Reajustements, lignesBons.Select(l => l.DalleId).ToHashSet()) is { } refusReaj) return Conflit(refusReaj);
                var reaj = (input.Reajustements ?? []).ToDictionary(r => r.DalleId);
                var ordre = 0;
                foreach (var l in lignesBons)
                {
                    var c = Chiffrer(ctx, l);
                    if (c.Prix is null) return Conflit($"La dalle {NomDalle.Citer(l.Reference, l.Emplacement)} ne figure dans aucun devis validé : son prix est inconnu.");
                    decimal? origine = null;
                    // Bon de poutres sans dalle de poutres au devis (type du projet changé depuis) : rien ne donne la quantité.
                    if (!c.AuForfait && bons.Any(b => b.ParPoutres && b.Id == l.BonLivraisonId))
                        return Conflit($"La dalle {NomDalle.Citer(l.Reference, l.Emplacement)} a été livrée en poutres mais son devis validé n'en chiffre pas.");
                    f.ParPoutres |= c.AuForfait;
                    if (reaj.TryGetValue(l.DalleId, out var r))
                    {
                        if (c.AuForfait) return Conflit($"La dalle {NomDalle.Citer(l.Reference, l.Emplacement)} se facture à la quantité 1 : pas de réajustement de surface.");
                        // Réajustement de la surface facturée (2026-12-17) : le montant et l'acompte déduit suivent la surface réajustée.
                        var surface = Math.Round(r.Surface, 2);
                        if (surface == c.Quantite) return Conflit($"La surface réajustée de la dalle {NomDalle.Citer(l.Reference, l.Emplacement)} est égale à celle du bon ({c.Quantite.ToString("N2", Fr)} m²).");
                        origine = c.Quantite;
                        c = Chiffrer(ctx, l, surface);
                        f.Reajustements.Add(new ReajustementSurface
                        {
                            DalleId = l.DalleId, Reference = l.Reference, SurfaceOrigine = origine.Value, SurfaceReajustee = surface, Type = r.Type!, Motif = r.Motif!.Trim(),
                            Par = user.UserName(), Le = DateTime.UtcNow,
                        });
                    }
                    f.Lignes.Add(new LigneFacture { Ordre = ordre++, Libelle = $"{l.Reference} · {l.Emplacement}", DalleId = l.DalleId, Surface = c.AuForfait ? null : c.Quantite, PrixM2 = c.Prix, MontantHT = c.Montant, SurfaceOrigine = origine });
                    f.AcompteDeduit += c.Acompte;
                }
                f.TotalHT = f.Lignes.Sum(x => x.MontantHT);
                f.Origine = bons.Count == 1 ? bons[0].Numero : $"{bons.Count} BL : {string.Join(", ", bons.Select(b => b.Numero))}";
            }
            else return Conflit("Type de facture inconnu.");

            f.NetHT = f.TotalHT - f.AcompteDeduit;
            f.Tva = Math.Round(f.NetHT * f.TauxTva / 100m, 2);
            f.TotalTTC = f.NetHT + f.Tva;
            f.Parts = Imputation.PartsLivraison(f);

            // Une facture à régler en espèces respecte le plafond par client et par mois civil, toutes entités confondues.
            if (f.ModeReglement == ModesPaiement.Especes)
            {
                var plafond = EncaissementsEndpoints.PlafondEspeces;
                var fr = new System.Globalization.CultureInfo("fr-FR");
                string DH(decimal v) => v.ToString("N2", fr) + " DH";
                if (f.TotalTTC > plafond)
                    return Conflit($"Une facture de {DH(f.TotalTTC)} TTC ne peut pas être réglée en espèces : le plafond est de {DH(plafond)} par client et par mois. Choisissez un autre mode de règlement.");
                var debut = new DateOnly(f.DateFacture.Year, f.DateFacture.Month, 1);
                var duMois = await db.Factures.AsNoTracking().Include(x => x.Avoirs)
                    .Where(x => x.ClientId == f.ClientId && x.ModeReglement == ModesPaiement.Especes && x.DateFacture >= debut && x.DateFacture < debut.AddMonths(1)).ToListAsync();
                var deja = duMois.Where(x => !x.Annulee).Sum(x => x.Du);
                if (deja + f.TotalTTC > plafond)
                    return Conflit($"Plafond des espèces dépassé pour ce client en {f.DateFacture.ToString("MMMM yyyy", fr)} : {DH(deja)} déjà facturés en espèces sur {DH(plafond)}. Il reste {DH(Math.Max(0, plafond - deja))} possibles en espèces.");
            }

            await using var tx = await db.Database.BeginTransactionAsync();
            var annee = f.DateFacture.Year;
            // Société réglée sur « Factures émises sans numéro » (BECOMAR, 2026-12-17) : la facture sort avec une référence interne, le numéro se saisit ensuite.
            if (await db.Entites.AsNoTracking().AnyAsync(e => e.Code == f.Entite && e.FacturesSansNumero))
            {
                f.SansNumero = true;
                f.ReferenceInterne = f.Numero = NumerotationManuelle.ReferenceFacture(annee, await db.NumeroSuivantAsync(NumerotationManuelle.CleFacture(f.Entite, annee)));
            }
            else f.Numero = $"FAC-{await db.NumeroSuivantAsync($"facture:{f.Entite}:{annee}"):00000}-{annee}";
            db.Factures.Add(f);
            foreach (var b in bons) b.FactureId = f.Id;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(Dto(f, true, numerotationManuelle: f.SansNumero, emplacements: await EmplacementsAsync(db, f.ProjetId)));
        });

        g.MapPost("/{id:guid}/numeroter", (Guid id, NumeroInput? input, FacturationDbContext db, ClaimsPrincipal user) => NumeroterAsync(id, input?.Numero, db, user));
    }

    private static readonly System.Globalization.CultureInfo Fr = new("fr-FR");

    /// <summary>
    /// Numérotation d'une facture émise sans numéro. Société à numérotation manuelle (BECOMAR, décision du 2026-12-17) : le numéro est SAISI
    /// par l'utilisateur, unique par société parmi les factures, puis figé. Autre société (facture restée sans numéro après une réaffectation,
    /// ou réglage décoché depuis) : numéro FAC du compteur de la société et de l'année de sa date. Même droit que l'émission.
    /// Une facture annulée par un avoir total ne se numérote pas.
    /// </summary>
    internal static async Task<IResult> NumeroterAsync(Guid id, string? saisi, FacturationDbContext db, ClaimsPrincipal user)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var f = await db.Factures.Include(x => x.Lignes).Include(x => x.Avoirs).Include(x => x.Reajustements).FirstOrDefaultAsync(x => x.Id == id);
        if (f is null) return Results.NotFound();
        if (!f.SansNumero) return Conflit($"Cette facture porte déjà son numéro {f.Numero}.");
        if (f.Annulee) return Conflit("Cette facture est annulée par un avoir total : elle ne reçoit pas de numéro.");
        var manuelle = NumerotationManuelle.Applicable(await db.Entites.AsNoTracking().FirstOrDefaultAsync(e => e.Code == f.Entite));
        var annee = f.DateFacture.Year;
        f.ReferenceInterne ??= f.Numero;
        if (manuelle)
        {
            if (NumerotationManuelle.Verifier(saisi) is { } refus) return Conflit(refus);
            var numero = NumerotationManuelle.Normaliser(saisi);
            if (await FactureNumeroUtiliseAsync(db, f.Entite, numero, f.Id)) return Conflit(NumerotationManuelle.MessageDoublon(numero));
            f.Numero = numero;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(saisi)) return Conflit("Cette société numérote ses factures par compteur : le numéro ne se saisit pas.");
            f.Numero = $"FAC-{await db.NumeroSuivantAsync($"facture:{f.Entite}:{annee}"):00000}-{annee}";
        }
        f.SansNumero = false;
        f.NumeroteLe = DateTime.UtcNow; f.NumerotePar = user.UserName(); f.UpdatedAt = DateTime.UtcNow;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Conflit(NumerotationManuelle.MessageDoublon(f.Numero)); }
        await tx.CommitAsync();
        await db.ImputerAsync([f]);
        return await ReponseAsync(db, f);
    }

    /// <summary>Numéro déjà porté par une autre facture de la société (numéro ou référence interne), sans tenir compte de la casse.</summary>
    internal static Task<bool> FactureNumeroUtiliseAsync(FacturationDbContext db, string entite, string numero, Guid sauf)
    {
        var n = numero.ToLower();
        return db.Factures.AsNoTracking().AnyAsync(x => x.Entite == entite && x.Id != sauf && (x.Numero.ToLower() == n || (x.ReferenceInterne != null && x.ReferenceInterne.ToLower() == n)));
    }

    /// <summary>Sociétés dont les factures et avoirs se numérotent à la main.</summary>
    internal static async Task<HashSet<string>> SocietesManuellesAsync(FacturationDbContext db) =>
        (await db.Entites.AsNoTracking().Where(e => e.FacturesSansNumero).Select(e => e.Code).ToListAsync()).ToHashSet();

    /// <summary>Réponse détaillée d'une facture, avec le mode de numérotation de sa société.</summary>
    internal static async Task<IResult> ReponseAsync(FacturationDbContext db, Facture f) =>
        Results.Ok(Dto(f, true, await PaiementsDe(db, f), await db.Entites.AsNoTracking().AnyAsync(e => e.Code == f.Entite && e.FacturesSansNumero), await EmplacementsAsync(db, f.ProjetId)));

    /// <summary>Emplacement des dalles livrées d'un projet, pour les nommer par leur niveau à l'écran (2026-12-25).</summary>
    private static async Task<Dictionary<Guid, string>> EmplacementsAsync(FacturationDbContext db, Guid projetId) =>
        (await db.BonsLivraison.AsNoTracking().Include(b => b.Lignes).Where(b => b.ProjetId == projetId).ToListAsync())
        .SelectMany(b => b.Lignes).GroupBy(l => l.DalleId).ToDictionary(g => g.Key, g => g.First().Emplacement);

    private static IResult Conflit(string message) => Results.Conflict(new { message });

    private sealed record Ctx(ProjetResume Projet, PartenaireLegal Client, IReadOnlyList<DevisValide> Devis, List<BonLivraison> Bons, List<Facture> Acomptes)
    {
        public decimal AcomptePct(Guid devisId) => Acomptes.Where(a => a.DevisId == devisId).Sum(a => a.AcomptePct ?? 0);
    }

    private static async Task<Ctx?> Contexte(Guid projetId, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IDevisLookup devis)
    {
        var projet = await projets.ProjetAsync(projetId);
        if (projet is null) return null;
        var client = await partenaires.LegalAsync(projet.ClientId);
        if (client is null) return null;
        var bons = await db.BonsLivraison.AsNoTracking().Include(b => b.Lignes).Where(b => b.ProjetId == projetId && b.FactureId == null)
            .OrderBy(b => b.DateLivraison).ThenBy(b => b.Numero).ToListAsync();
        var acomptes = await db.Factures.AsNoTracking().Where(f => f.ProjetId == projetId && f.Type == TypesFacture.Acompte && !f.Avoirs.Any(a => a.Total && !a.Annule)).ToListAsync();
        return new Ctx(projet, client, await devis.ValidesAsync(projetId), bons, acomptes);
    }

    private static string? Refus(Ctx c) =>
        c.Projet.Supprime ? "Un projet supprimé est en lecture seule."
        : c.Projet.Bloque ? "Projet bloqué : la facturation est suspendue."
        : c.Devis.Count == 0 ? "Aucun devis validé pour ce projet : la facturation reprend les prix du devis validé."
        : c.Client.Manques.Count > 0 ? $"Fiche du client incomplète pour facturer : il manque {string.Join(", ", c.Client.Manques)}."
        : null;

    /// <summary>Prix d'une dalle livrée : celui du devis validé le plus récent qui la contient. L'acompte de ce devis est déduit au prorata.</summary>
    /// <param name="surface">Surface réajustée à la facturation, à la place de celle du bon.</param>
    private static (LigneLivraison Ligne, decimal? Prix, decimal Montant, decimal Acompte, decimal Quantite, decimal AcomptePct, bool AuForfait) Chiffrer(Ctx c, LigneLivraison l, decimal? surface = null)
    {
        // Surface facturée par défaut : celle du bon, la surface d'exécution (2026-12-17).
        var d = c.Devis.FirstOrDefault(x => x.PrixNet.ContainsKey(l.DalleId));
        // Dalle de poutres : quantité 1, le montant est son prix net au devis.
        var forfait = d?.Forfaitaire(l.DalleId) == true;
        var quantite = forfait ? 1 : surface ?? SurfaceFacturation.ParDefaut(l);
        if (d is null) return (l, null, 0, 0, quantite, 0, false);
        var prix = d.PrixNet[l.DalleId];
        var montant = Math.Round(prix * quantite, 2);
        var pct = Math.Min(100, c.AcomptePct(d.Id));
        return (l, prix, montant, Math.Round(montant * pct / 100m, 2), quantite, pct, forfait);
    }

    internal static DateOnly Jour => Aujourdhui;

    /// <summary>Paiements reçus sur les dalles d'une facture (ou, avant le suivi par dalle, sur la facture elle-même).</summary>
    internal static async Task<List<Encaissement>> PaiementsDe(FacturationDbContext db, Facture f)
    {
        var dalles = f.Parts.Select(p => p.DalleId).ToHashSet();
        var tous = await db.Encaissements.AsNoTracking().Where(e => e.ProjetId == f.ProjetId || e.FactureId == f.Id).ToListAsync();
        return tous.Where(e => e.FactureId == f.Id || e.Dalles.Any(d => dalles.Contains(d.DalleId))).ToList();
    }

    /// <param name="numerotationManuelle">La société numérote à la main : « Saisir le numéro » au lieu de « Attribuer le numéro ».</param>
    internal static object Dto(Facture f, bool detail, IEnumerable<Encaissement>? paiements = null, bool numerotationManuelle = false, IReadOnlyDictionary<Guid, string>? emplacements = null) => new
    {
        id = f.Id, numero = f.Numero, ancienNumero = f.AncienNumero, parPoutres = f.ParPoutres,
        sansNumero = f.SansNumero, referenceInterne = f.ReferenceInterne, numeroteLe = f.NumeroteLe, numerotePar = f.NumerotePar, numerotationManuelle,
        numeroAffiche = f.SansNumero ? $"Sans numéro · {f.Numero}" : f.Numero, entite = f.Entite, type = f.Type, projetId = f.ProjetId, projetCode = f.ProjetCode, projet = f.ProjetLibelle,
        client = f.ClientNom, clientIdentifiants = f.ClientIdentifiants, clientAdresse = f.ClientAdresse,
        dateFacture = f.DateFacture, echeance = f.Echeance, modeReglement = f.ModeReglement, origine = f.Origine, devisNumero = f.DevisNumero, acomptePct = f.AcomptePct,
        totalHT = f.TotalHT, acompteDeduit = f.AcompteDeduit, netHT = f.NetHT, tauxTva = f.TauxTva, tva = f.Tva, totalTTC = f.TotalTTC,
        avoirsTTC = f.Avoirs_TTC, du = f.Du, regle = f.Regle, reste = f.Reste, effetsEnAttente = f.EffetsEnAttente, aCouvrir = f.ACouvrir, statut = Statut(f), statutLabel = Statuts[Statut(f)], signePar = f.SignePar, signeLe = f.SigneLe, emisPar = f.EmisPar, emisLe = f.CreatedAt,
        lignes = detail ? f.Lignes.OrderBy(l => l.Ordre).Select(l => new { libelle = l.Libelle, surface = l.Surface, surfaceOrigine = l.SurfaceOrigine, prixM2 = l.PrixM2, montantHT = l.MontantHT }) : null,
        // Motif du réajustement : à l'écran seulement, il n'est pas imprimé.
        reajustements = detail ? f.Reajustements.OrderBy(r => r.Reference).Select(r => new
        {
            reference = r.Reference, emplacement = emplacements?.GetValueOrDefault(r.DalleId), surfaceOrigine = r.SurfaceOrigine, surfaceReajustee = r.SurfaceReajustee, ecart = r.Ecart,
            type = r.Type, typeLabel = TypesReajustement.Libelles.GetValueOrDefault(r.Type, r.Type), motif = r.Motif, par = r.Par, le = r.Le,
        }) : null,
        encaissements = detail ? (paiements ?? []).OrderBy(e => e.DatePaiement).ThenBy(e => e.CreatedAt).Select(e => new
        {
            id = e.Id, datePaiement = e.DatePaiement, mode = e.Mode, modeLabel = ModesPaiement.Libelles.GetValueOrDefault(e.Mode, e.Mode), montant = e.Montant,
            reference = e.Reference, banque = e.Banque, numeroRecu = e.NumeroRecu, echeanceEffet = e.EcheanceEffet, enAttente = e.EnAttente(Aujourdhui), remboursement = e.Remboursement, saisiPar = e.SaisiPar, annule = e.Annule, motifAnnulation = e.MotifAnnulation, annulePar = e.AnnulePar,
            dalles = e.Dalles.Select(x => new { reference = x.Reference, emplacement = emplacements?.GetValueOrDefault(x.DalleId), montant = x.Montant }),
        }) : null,
        avoirs = detail ? f.Avoirs.OrderBy(a => a.DateAvoir).ThenBy(a => a.Numero).Select(a => new
        {
            id = a.Id, numero = a.Numero, ancienNumero = a.AncienNumero,
            sansNumero = a.SansNumero, referenceInterne = a.ReferenceInterne, numeroteLe = a.NumeroteLe, numerotePar = a.NumerotePar, dateAvoir = a.DateAvoir, motif = a.Motif, total = a.Total,
            montantHT = a.MontantHT, tva = a.Tva, totalTTC = a.TotalTTC, emisPar = a.EmisPar, signePar = a.SignePar, signeLe = a.SigneLe,
            annule = a.Annule, motifAnnulation = a.MotifAnnulation, annulePar = a.AnnulePar,
        }) : null,
        plafondEspeces = EncaissementsEndpoints.PlafondEspeces,
    };
}
