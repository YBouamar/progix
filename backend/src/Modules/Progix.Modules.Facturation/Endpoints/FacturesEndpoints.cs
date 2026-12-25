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

/// <summary>Réajustement de la surface facturée d'une dalle du bon : nouvelle surface (en plus ou en moins), type et motif obligatoires.</summary>
public record ReajustementInput(Guid DalleId, decimal Surface, string? Type, string? Motif);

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
        var g = app.MapGroup("/api/factures").WithTags("Facturation").RequireAuthorization().Exige(Droits.Factures);

        g.MapGet("/", async (FacturationDbContext db, string? statut, Guid? projetId, int? annee, string? q, string? entite, [AsParameters] FiltresFactures filtres, int page = 1, int pageSize = 20) =>
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = filtres.Appliquer(db.Factures.AsNoTracking().Include(f => f.Avoirs).AsQueryable());
            // Société : imposée par le contrôle des droits pour une personne d'une seule société ; choix multiple sinon.
            if (FiltresListe.Valeurs(entite) is { Length: > 0 } ents) query = query.Where(f => ents.Contains(f.Entite));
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
            toutes = toutes.Where(filtres.Garde).ToList();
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
                        id = b.Id, numero = b.Numero, dateLivraison = b.DateLivraison, surface = b.SurfaceAffichee, surfaceExecution = b.SurfaceAffichee, surfaceDalle = b.Surface,
                        facturable = lignes.All(l => l.Prix != null),
                        totalHT = lignes.Sum(l => l.Montant), acompte = lignes.Sum(l => l.Acompte),
                        // Une ligne au m² (unite null) peut recevoir un réajustement de surface ; le pourcentage d'acompte permet de recalculer l'aperçu.
                        lignes = lignes.Select(l => new
                        {
                            dalleId = l.Ligne.DalleId, reference = l.Ligne.Reference, emplacement = l.Ligne.Emplacement, surface = l.Quantite, surfaceExecution = l.Ligne.SurfaceAffichee,
                            surfaceDalle = l.Ligne.Surface, ecartDalle = SurfaceFacturation.EcartDalle(l.Ligne),
                            unite = l.Unite, prixM2 = l.Prix, montantHT = l.Montant, acomptePct = l.AcomptePct,
                        }),
                    };
                }),
            });
        });

        g.MapPost("/", async (FactureInput input, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IDevisLookup devis, ClaimsPrincipal user, IEnumerable<IEspecesClient> autres) =>
        {
            var ctx = await Contexte(input.ProjetId, db, projets, partenaires, devis);
            // Projet de l'autre société (compte limité à une société) : refus 403 commun à toutes les actions.
            if (ctx is null) return Results.NotFound();
            if (user.RefusProjet(ctx.Projet) is { } interdit) return interdit;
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
                    if (reaj.TryGetValue(l.DalleId, out var r))
                    {
                        // Réajustement de la surface facturée : seulement sur une ligne au m² ; le montant et l'acompte déduit suivent la surface réajustée.
                        if (c.Unite is not null) return Conflit($"La dalle {NomDalle.Citer(l.Reference, l.Emplacement)} est facturée à l'unité « {c.Unite} » : seule une surface au m² se réajuste.");
                        var surface = Math.Round(r.Surface, 2);
                        if (surface == c.Quantite) return Conflit($"La surface réajustée de la dalle {NomDalle.Citer(l.Reference, l.Emplacement)} est égale à celle du bon ({FormatFr.Nombre(c.Quantite)} m²).");
                        origine = c.Quantite;
                        c = Chiffrer(ctx, l, surface);
                        f.Reajustements.Add(new ReajustementSurface
                        {
                            DalleId = l.DalleId, Reference = l.Reference, SurfaceOrigine = origine.Value, SurfaceReajustee = surface, Type = r.Type!, Motif = r.Motif!.Trim(),
                            Par = user.UserName(), Le = DateTime.UtcNow,
                        });
                    }
                    f.Lignes.Add(new LigneFacture { Ordre = ordre++, Libelle = $"{l.Reference} · {l.Emplacement}", DalleId = l.DalleId, Surface = c.Quantite, PrixM2 = c.Prix, MontantHT = c.Montant, Unite = c.Unite, SurfaceOrigine = origine });
                    f.AcompteDeduit += c.Acompte;
                }
                f.TotalHT = f.Lignes.Sum(x => x.MontantHT);
                f.Origine = bons.Count == 1 ? bons[0].Numero : $"{bons.Count} {(bons.All(b => b.Intervention) ? "BI" : "BL")} : {string.Join(", ", bons.Select(b => b.Numero))}";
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
                static string DH(decimal v) => FormatFr.DH(v);
                if (f.TotalTTC > plafond)
                    return Conflit($"Une facture de {DH(f.TotalTTC)} TTC ne peut pas être réglée en espèces : le plafond est de {DH(plafond)} par client et par mois. Choisissez un autre mode de règlement.");
                var debut = new DateOnly(f.DateFacture.Year, f.DateFacture.Month, 1);
                var duMois = await db.Factures.AsNoTracking().Include(x => x.Avoirs)
                    .Where(x => x.ClientId == f.ClientId && x.ModeReglement == ModesPaiement.Especes && x.DateFacture >= debut && x.DateFacture < debut.AddMonths(1)).ToListAsync();
                var deja = duMois.Where(x => !x.Annulee).Sum(x => x.Du) + await EncaissementsEndpoints.EspecesAutresModules(autres, f.ClientId, f.DateFacture);
                if (deja + f.TotalTTC > plafond)
                    return Conflit($"Plafond des espèces dépassé pour ce client en {f.DateFacture.ToString("MMMM yyyy", fr)} : {DH(deja)} déjà facturés en espèces sur {DH(plafond)}. Il reste {DH(Math.Max(0, plafond - deja))} possibles en espèces.");
            }

            await using var tx = await db.Database.BeginTransactionAsync();
            var annee = f.DateFacture.Year;
            // Société réglée sur « Factures émises sans numéro » (BECOMAR) : la facture sort avec une référence interne, le numéro FAC viendra ensuite.
            if (await db.Entites.AsNoTracking().AnyAsync(e => e.Code == f.Entite && e.FacturesSansNumero))
            {
                f.SansNumero = true;
                f.ReferenceInterne = f.Numero = ReferenceInterne(f.Entite, annee, await db.NumeroSuivantAsync(CleSansNumero(f.Entite, annee)));
            }
            else f.Numero = $"FAC-{await db.NumeroSuivantAsync($"facture:{f.Entite}:{annee}"):00000}-{annee}";
            db.Factures.Add(f);
            foreach (var b in bons) b.FactureId = f.Id;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            // Même réponse que la lecture (AN-09) : les paiements déjà reçus sur les dalles s'imputent sur la nouvelle facture.
            await db.ImputerAsync([f]);
            return await ReponseAsync(db, f);
        });

        g.MapPost("/{id:guid}/numeroter", (Guid id, NumeroInput? input, FacturationDbContext db, ClaimsPrincipal user, IEnumerable<INumerosVenteDirecte> ventes) =>
            NumeroterAsync(id, input?.Numero, db, user, ventes));
    }

    /// <summary>Clé du compteur des références internes des factures sans numéro, par société et par an.</summary>
    internal static string CleSansNumero(string entite, int annee) => $"facture-sn:{entite}:{annee}";
    internal static string ReferenceInterne(string entite, int annee, int n) => $"SN-{n:00000}-{annee}";

    /// <summary>
    /// Numérotation d'une facture émise sans numéro. Société à numérotation manuelle (BECOMAR, décision du 2026-12-17) : le numéro est SAISI
    /// par l'utilisateur, unique par société parmi les factures (post-tension et ventes directes), puis figé. Autre société (facture restée sans
    /// numéro après une réaffectation, ou réglage décoché depuis) : numéro FAC du compteur de la société et de l'année de sa date.
    /// Même droit que l'émission. Une facture annulée par un avoir total ne se numérote pas (comportement gardé, à confirmer).
    /// </summary>
    internal static async Task<IResult> NumeroterAsync(Guid id, string? saisi, FacturationDbContext db, ClaimsPrincipal user, IEnumerable<INumerosVenteDirecte> ventes)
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
            if (await FactureNumeroUtiliseAsync(db, ventes, f.Entite, numero, f.Id)) return Conflit(NumerotationManuelle.MessageDoublon(numero));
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

    /// <summary>Numéro déjà porté par une autre facture de la société : numéro ou référence interne en post-tension, numéro en vente directe.</summary>
    internal static async Task<bool> FactureNumeroUtiliseAsync(FacturationDbContext db, IEnumerable<INumerosVenteDirecte> ventes, string entite, string numero, Guid sauf)
    {
        var n = numero.ToLower();
        if (await db.Factures.AsNoTracking().AnyAsync(x => x.Entite == entite && x.Id != sauf && (x.Numero.ToLower() == n || (x.ReferenceInterne != null && x.ReferenceInterne.ToLower() == n))))
            return true;
        foreach (var v in ventes) if (await v.UtiliseAsync(TypesNumero.Facture, entite, numero)) return true;
        return false;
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
    /// <param name="surface">Surface réajustée à la facturation, à la place de celle du bon (ligne au m² seulement).</param>
    private static (LigneLivraison Ligne, decimal? Prix, decimal Montant, decimal Acompte, decimal Quantite, string? Unite, decimal AcomptePct) Chiffrer(Ctx c, LigneLivraison l, decimal? surface = null)
    {
        var d = c.Devis.FirstOrDefault(x => x.PrixNet.ContainsKey(l.DalleId));
        if (d is null) return (l, null, 0, 0, SurfaceFacturation.ParDefaut(l), null, 0);
        var prix = d.PrixNet[l.DalleId];
        // Ligne de devis dans une autre unité que le m² (forfait, ml, u, h) : la quantité du devis est facturée, pas la surface livrée.
        var q = d.Quantites?.GetValueOrDefault(l.DalleId);
        // Surface facturée par défaut : celle du bon, la surface d'exécution (2026-12-17).
        var quantite = q?.Quantite ?? surface ?? SurfaceFacturation.ParDefaut(l);
        var montant = Math.Round(prix * quantite, 2);
        var pct = Math.Min(100, c.AcomptePct(d.Id));
        return (l, prix, montant, Math.Round(montant * pct / 100m, 2), quantite, q?.Unite, pct);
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
        id = f.Id, numero = f.Numero, ancienNumero = f.AncienNumero,
        sansNumero = f.SansNumero, referenceInterne = f.ReferenceInterne, numeroteLe = f.NumeroteLe, numerotePar = f.NumerotePar, numerotationManuelle,
        numeroAffiche = f.SansNumero ? $"Sans numéro · {f.Numero}" : f.Numero, entite = f.Entite, type = f.Type, projetId = f.ProjetId, projetCode = f.ProjetCode, projet = f.ProjetLibelle,
        client = f.ClientNom, clientIdentifiants = f.ClientIdentifiants, clientAdresse = f.ClientAdresse,
        dateFacture = f.DateFacture, echeance = f.Echeance, modeReglement = f.ModeReglement, origine = f.Origine, origineLabel = Facture.LibelleBons(f.Origine), devisNumero = f.DevisNumero, acomptePct = f.AcomptePct,
        totalHT = f.TotalHT, acompteDeduit = f.AcompteDeduit, netHT = f.NetHT, tauxTva = f.TauxTva, tva = f.Tva, totalTTC = f.TotalTTC,
        avoirsTTC = f.Avoirs_TTC, du = f.Du, regle = f.Regle, reste = f.Reste, effetsEnAttente = f.EffetsEnAttente, aCouvrir = f.ACouvrir, statut = Statut(f), statutLabel = Statuts[Statut(f)], signePar = f.SignePar, signeLe = f.SigneLe, emisPar = f.EmisPar, emisLe = f.CreatedAt,
        lignes = detail ? f.Lignes.OrderBy(l => l.Ordre).Select(l => new { libelle = l.Libelle, surface = l.Surface, surfaceOrigine = l.SurfaceOrigine, prixM2 = l.PrixM2, montantHT = l.MontantHT }) : null,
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
            id = a.Id, numero = a.Numero, ancienNumero = a.AncienNumero, dateAvoir = a.DateAvoir, motif = a.Motif, total = a.Total,
            sansNumero = a.SansNumero, referenceInterne = a.ReferenceInterne, numeroteLe = a.NumeroteLe, numerotePar = a.NumerotePar,
            montantHT = a.MontantHT, tva = a.Tva, totalTTC = a.TotalTTC, emisPar = a.EmisPar, signePar = a.SignePar, signeLe = a.SigneLe,
            annule = a.Annule, motifAnnulation = a.MotifAnnulation, annulePar = a.AnnulePar,
        }) : null,
        plafondEspeces = EncaissementsEndpoints.PlafondEspeces,
    };
}
