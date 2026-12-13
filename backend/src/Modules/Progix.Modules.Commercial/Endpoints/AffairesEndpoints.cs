using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Endpoints.FichesEndpoints;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Affaires (/api/commercial/affaires), lot 6 : pipeline et dates, perte et concurrents, comptes rendus, étude et offre, prochaine action,
/// liens vers les pièces de PROGIX et lecture de ces pièces, PDF du devis signé et cacheté (D8), demande d'étude, livraisons prévues.
/// Statuts automatiques d'après les pièces liées (D4, D16) : <see cref="PiecesAffaires"/>, recalculé à l'ouverture de l'affaire.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// <list type="bullet">
/// <item>Lecture : périmètre <see cref="Perimetre.Affaires"/> (le technico-commercial voit ses affaires, le technicien d'étude les siennes).</item>
/// <item>Écriture : droit « com_affaires » en modification, et pour un technico-commercial seulement sur ses affaires. Le technicien d'étude
/// écrit l'étude et l'offre et les comptes rendus de ses affaires sans autre droit.</item>
/// <item>Coordonnées du décideur masquées sans « com_coordonnees » ; une coordonnée vide se complète, une existante ne se remplace pas.</item>
/// </list>
/// </summary>
public static class AffairesEndpoints
{
    public record SaisieAffaire(Guid? FicheId, Guid? PartenaireId, string? Entite, Guid? CommercialId, string? Projet, string? TypeProjet, string? Ville,
        string? Adresse, decimal? Surface, decimal? CaEstime, List<string>? Produits, string? Source, DateOnly? DateAppelOffre, DateOnly? DateDebutLivraison,
        string? ObservationsMarche, Guid? MaitreOuvrageId, Guid? ArchitecteId, Guid? BetId, Guid? BctId, string? DecideurNom, string? DecideurFonction,
        string? DecideurTelephone, string? DecideurEmail);

    public record SaisieStatutAffaire(string? Statut);
    public record SaisiePerte(string? Motif, string? Detail, Guid? ConcurrentId, string? ConcurrentNom, string? ProduitPerdu, string? Justificatif, string? Observations);
    public record SaisieActiviteAffaire(string? Type, string? Contenu, DateTime? Date, string? ProchaineAction, DateOnly? ProchaineActionDate);
    public record SaisieEtude(bool PlanArchiRecu, string? PlanArchiFormat, bool PlanBARecu, string? PlanBAFormat, bool OptimisationEtude, bool EtudeComparative,
        bool EtudeParasismique, bool PlanDePose, bool PriseDeCotes, string? DevisUnite, Guid? TechnicienId, DateOnly? DebutEtude, DateOnly? DateOffre);
    public record SaisieProchaineAction(string? Action, DateOnly? Date);
    public record SaisieLien(string? Type, Guid? CibleId);
    public record SaisieDemandeEtude(string? Commentaire);
    public record LignePrevision(int Annee, int Mois, decimal? Montant);
    public record SaisiePrevisions(List<LignePrevision>? Lignes);

    /// <summary>Unités du devis à l'étude : mètre linéaire ou mètre carré.</summary>
    public static readonly string[] Unites = ["ml", "m2"];

    private static DateOnly Aujourdhui => DateOnly.FromDateTime(DateTime.UtcNow);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/affaires").WithTags("Commercial : affaires").RequireAuthorization()
            .Exige(u => u.Peut(Droits.ComAffaires) || u.Peut(Droits.ComCarnet) || u.AQualite(Droits.QualiteIngenieur) || u.Peut(Droits.EtudesAffectation),
                "Vous n'avez pas accès aux affaires.");

        // ---------- Liste et colonnes du pipeline

        g.MapGet("/", async (string? q, Guid? commercialId, string? source, string? statut, string? entite, Guid? ficheId, Guid? partenaireId,
            CommercialDbContext db, Perimetre perimetre, IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            var requete = perimetre.Affaires(user).AsNoTracking();
            // Affaires d'un client : par sa fiche, ou par le partenaire (sélecteur d'affaire d'une réclamation, projet créé depuis une affaire).
            if (ficheId is { } fid) requete = requete.Where(a => a.FicheId == fid);
            if (partenaireId is { } pid) requete = requete.Where(a => db.Fiches.Any(f => f.Id == a.FicheId && f.PartenaireId == pid));
            if (user.FiltreEntite(entite) is { } e) requete = requete.Where(a => a.Entite == e);
            if (commercialId is { } cid && !Perimetre.LimiteAuPortefeuille(user)) requete = requete.Where(a => a.CommercialId == cid);
            if (!string.IsNullOrWhiteSpace(source)) requete = requete.Where(a => a.Source == source);
            if (!string.IsNullOrWhiteSpace(statut)) requete = requete.Where(a => a.Statut == statut);
            if (Net(q) is { } texte)
            {
                // Recherche : projet, numéro, ville, client, et prescripteurs (BET, architecte, maître d'ouvrage, bureau de contrôle).
                var like = $"%{texte}%";
                var fiches = db.Fiches.Where(f => EF.Functions.ILike(f.RaisonSociale, like)).Select(f => f.Id);
                var cites = (await partenaires.RechercherAsync(texte)).ToList();
                requete = requete.Where(a => EF.Functions.ILike(a.Projet, like) || EF.Functions.ILike(a.Code, like) || EF.Functions.ILike(a.Ville ?? "", like)
                    || fiches.Contains(a.FicheId)
                    || (a.BetId != null && cites.Contains(a.BetId.Value)) || (a.ArchitecteId != null && cites.Contains(a.ArchitecteId.Value))
                    || (a.MaitreOuvrageId != null && cites.Contains(a.MaitreOuvrageId.Value)) || (a.BctId != null && cites.Contains(a.BctId.Value)));
            }
            var affaires = await requete.OrderByDescending(a => a.UpdatedAt).Take(1000).ToListAsync();
            var ficheIds = affaires.Select(a => a.FicheId).Distinct().ToList();
            var clients = await db.Fiches.AsNoTracking().Where(f => ficheIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => new { f.RaisonSociale, f.Statut, f.PartenaireId });
            var colonnes = StatutsAffaire.Pipeline.Append(StatutsAffaire.Ratee).Select(s => new
            {
                statut = s, libelle = Pipeline.Libelle(s), nombre = affaires.Count(a => a.Statut == s), caEstime = affaires.Where(a => a.Statut == s).Sum(a => a.CaEstime ?? 0),
            });
            var jour = Aujourdhui;
            return Results.Ok(new
            {
                total = affaires.Count,
                caEnCours = affaires.Where(a => StatutsAffaire.Ouverts.Contains(a.Statut)).Sum(a => a.CaEstime ?? 0),
                colonnes,
                items = affaires.Select(a => new
                {
                    id = a.Id, code = a.Code, entite = a.Entite, ficheId = a.FicheId, partenaireId = clients.GetValueOrDefault(a.FicheId)?.PartenaireId, client = clients.GetValueOrDefault(a.FicheId)?.RaisonSociale,
                    clientStatut = clients.GetValueOrDefault(a.FicheId)?.Statut, projet = a.Projet, ville = a.Ville, statut = a.Statut, source = a.Source,
                    commercialId = a.CommercialId, commercialNom = a.CommercialNom, technicienId = a.TechnicienId, technicienNom = a.TechnicienNom,
                    caEstime = a.CaEstime, dateOffre = a.DateOffre, joursDepuisOffre = a.Statut == StatutsAffaire.DevisRemis && a.DateOffre is { } o ? jour.DayNumber - o.DayNumber : (int?)null,
                    prochaineAction = a.ProchaineAction, prochaineActionDate = a.ProchaineActionDate, actionEnRetard = a.ProchaineActionDate is { } d && d < jour,
                    dateAccroche = a.DateAccroche, dateCloture = a.DateCloture, modifieLe = a.UpdatedAt,
                }),
            });
        });

        // Listes du formulaire propres aux affaires (les listes réglables viennent de /api/commercial/parametres/referentiels).
        g.MapGet("/options", async (IUtilisateursLookup utilisateurs, ClaimsPrincipal user) => Results.Ok(new
        {
            commerciaux = Perimetre.LimiteAuPortefeuille(user) ? [] : (await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial)).Select(u => new { id = u.Id, nom = u.Nom }),
            techniciens = (await utilisateurs.ParQualiteAsync(Droits.QualiteIngenieur)).Select(u => new { id = u.Id, nom = u.Nom }),
            statuts = StatutsAffaire.Pipeline.Append(StatutsAffaire.Ratee).Select(s => new { code = s, libelle = Pipeline.Libelle(s), manuel = Pipeline.SaisisALaMain.Contains(s) }),
            unites = Unites,
        }));

        // ---------- Fiche de l'affaire (recalculée à l'ouverture : la lecture des pièces fait foi)

        g.MapGet("/{id:guid}", async (Guid id, HttpContext http, CommercialDbContext db, Perimetre perimetre, IPartenairesLookup partenaires,
            IProjetsLookup projets, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var service = PiecesAffaires.Creer(http.RequestServices);
            if (a.Statut != StatutsAffaire.Ratee && await db.Liens.AnyAsync(l => l.AffaireId == id)) await service.RecalculerAsync([a]);
            var lecture = (await service.LireAsync([a])).Single();
            var fiche = await db.Fiches.AsNoTracking().FirstAsync(f => f.Id == a.FicheId);
            var prescripteurs = new[] { a.MaitreOuvrageId, a.ArchitecteId, a.BetId, a.BctId }.OfType<Guid>().ToList();
            var noms = prescripteurs.Count == 0 ? new Dictionary<Guid, string>() : await partenaires.NomsAsync(prescripteurs);
            object? Prescripteur(Guid? pid) => pid is { } x ? new { id = x, nom = noms.GetValueOrDefault(x) } : null;
            var concurrent = a.ConcurrentId is { } cid ? await db.Concurrents.AsNoTracking().Where(c => c.Id == cid).Select(c => new { id = c.Id, nom = c.Nom }).FirstOrDefaultAsync() : null;

            // Après le lien, le projet fait foi pour ville, surface et intervenants (réserve L12) ; l'affaire garde sa copie d'avant le lien.
            object? projetLie = null;
            if (lecture.Liens.FirstOrDefault(l => l.Lien.Type == TypesPiece.Projet && l.Etat == EtatsLien.Actif) is { } lp
                && await projets.ProjetAsync(lp.Lien.CibleId, avecDalles: true) is { } p)
            {
                var intervenants = await projets.IntervenantsAsync(p.Id);
                var nomsIntervenants = intervenants.Count == 0 ? new Dictionary<Guid, string>() : await partenaires.NomsAsync(intervenants.Select(i => i.PartenaireId));
                projetLie = new
                {
                    id = p.Id, code = p.Code, libelle = p.Libelle, ville = p.Ville, surface = p.Dalles.Sum(d => d.Surface), dalles = p.Dalles.Count, statut = p.Statut,
                    intervenants = intervenants.Select(i => new { role = i.Role, roleLabel = i.RoleLabel, partenaireId = i.PartenaireId, nom = nomsIntervenants.GetValueOrDefault(i.PartenaireId) }),
                };
            }
            var chronologie = await db.Activites.AsNoTracking().Where(x => x.AffaireId == id).OrderByDescending(x => x.Date).Take(300)
                .Select(x => new { id = x.Id, type = x.Type, date = x.Date, contenu = x.Contenu, auteurNom = x.AuteurNom }).ToListAsync();
            var previsions = await db.LivraisonsPrevues.AsNoTracking().Where(x => x.AffaireId == id).OrderBy(x => x.Annee).ThenBy(x => x.Mois)
                .Select(x => new { annee = x.Annee, mois = x.Mois, montant = x.Montant }).ToListAsync();
            var ecrire = PeutModifier(user, a);
            return Results.Ok(new
            {
                affaire = Vue(a, user),
                fiche = new { id = fiche.Id, raisonSociale = fiche.RaisonSociale, statut = fiche.Statut, partenaireId = fiche.PartenaireId },
                prescripteurs = new { maitreOuvrage = Prescripteur(a.MaitreOuvrageId), architecte = Prescripteur(a.ArchitecteId), bet = Prescripteur(a.BetId), bct = Prescripteur(a.BctId) },
                concurrent,
                projetLie,
                liens = await LiensAsync(lecture, user, fichiers),
                pieces = Etat(lecture.Etat),
                chronologie,
                livraisonsPrevues = previsions,
                coordonneesMasquees = !Perimetre.VoitCoordonnees(user),
                droits = new
                {
                    peutModifier = ecrire,
                    peutEtude = ecrire || EstTechnicien(user, a),
                    peutChangerCommercial = ecrire && !Perimetre.LimiteAuPortefeuille(user),
                    peutLier = ecrire && fiche.PartenaireId is not null,
                    peutPrevoir = PeutPrevoir(user, a),
                    voitCoordonnees = Perimetre.VoitCoordonnees(user),
                    statutsPossibles = ecrire ? Pipeline.SaisisALaMain.Where(s => s != a.Statut && Pipeline.RefusManuel(a.Statut, s, lecture.Etat) is null) : [],
                    peutPerdre = ecrire && Pipeline.RefusPerte(lecture.Etat) is null,
                },
            });
        });

        // ---------- Création et modification

        g.MapPost("/", async (SaisieAffaire s, CommercialDbContext db, Perimetre perimetre, NumerotationCommercial numerotation, IUtilisateursLookup utilisateurs,
            IPartenairesLookup partenaires, IPartenairesEcriture ecriture, IEnumerable<IChiffreAffairesClients> chiffres, ClaimsPrincipal user) =>
        {
            // Client : une fiche visible (le technico-commercial, son portefeuille), ou un partenaire dont la fiche se crée à la première utilisation.
            FicheCommerciale? fiche = null;
            if (s.FicheId is { } fid) fiche = await perimetre.Fiches(user).FirstOrDefaultAsync(f => f.Id == fid);
            else if (s.PartenaireId is { } pid)
            {
                var (f, refus) = await new Rattachement(db, ecriture, partenaires, chiffres).FichePourPartenaireAsync(pid);
                if (f is null) return Conflit(refus!);
                fiche = await perimetre.Fiches(user).AnyAsync(x => x.Id == f.Id) ? f : null;
                if (fiche is null) return RefusEntite.Refuser("Ce client n'est pas dans votre portefeuille : ouvrez sa fiche pour vous l'affecter.");
            }
            if (fiche is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["ficheId"] = ["Choisissez un client ou un prospect."] });
            if (fiche.Archive) return Conflit("Ce prospect est archivé : restaurez-le avant de lui ouvrir une affaire.");

            var entite = Net(s.Entite) ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(entite)) return Conflit("Société inconnue.");
            if (user.RefusPiece(entite) is { } refusSociete) return refusSociete;

            // Commercial (D2) : la direction le choisit, sinon le titulaire du client chez la société, sinon soi-même ; le technico-commercial, soi-même.
            var titulaire = await db.Conditions.AsNoTracking().Where(c => c.FicheId == fiche.Id && c.Entite == entite && c.CommercialId != null)
                .Select(c => new { c.CommercialId, c.CommercialNom }).FirstOrDefaultAsync();
            Guid? commercialId;
            if (Perimetre.LimiteAuPortefeuille(user))
            {
                if (titulaire is not null && titulaire.CommercialId != user.UserId())
                    return RefusEntite.Refuser($"Ce client est suivi par {titulaire.CommercialNom} chez {RefusEntite.Libelle(entite)}.");
                commercialId = user.UserId();
            }
            else commercialId = s.CommercialId ?? titulaire?.CommercialId ?? (user.AQualite(Droits.QualiteCommercial) ? user.UserId() : null);
            if (commercialId is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["commercialId"] = ["Choisissez le commercial de l'affaire."] });
            var (commercial, erreurCommercial) = await CommercialAsync(utilisateurs, commercialId.Value, entite);
            if (commercial is null) return Conflit(erreurCommercial!);

            var erreurs = await ValiderAsync(db, s, partenaires, null, user);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            var a = new Affaire
            {
                Entite = entite, FicheId = fiche.Id, CommercialId = commercial.Id, CommercialNom = commercial.Nom,
                Code = await numerotation.ProchainAsync(Domain.TypesNumero.Affaire, entite, DateTime.UtcNow.Year),
            };
            Ecrire(a, s, user);
            db.Affaires.Add(a);
            Tracer(db, a, user, "Affaire créée.");
            await db.SaveChangesAsync();
            return Results.Ok(new { id = a.Id, code = a.Code });
        }).Exige(Droits.ComAffaires, Droits.Modification);

        g.MapPut("/{id:guid}", async (Guid id, SaisieAffaire s, CommercialDbContext db, Perimetre perimetre, IUtilisateursLookup utilisateurs,
            IPartenairesLookup partenaires, IProjetsStatut statutProjets, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas modifier cette affaire.");
            var erreurs = await ValiderAsync(db, s, partenaires, a, user);
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);

            // Changement de commercial : réservé à qui n'est pas limité à son portefeuille ; les projets liés le suivent (D2).
            if (s.CommercialId is { } cid && cid != a.CommercialId)
            {
                if (Perimetre.LimiteAuPortefeuille(user)) return RefusEntite.Refuser("Le commercial d'une affaire se change par la direction commerciale.");
                var (commercial, erreur) = await CommercialAsync(utilisateurs, cid, a.Entite);
                if (commercial is null) return Conflit(erreur!);
                Tracer(db, a, user, $"Commercial : {a.CommercialNom} → {commercial.Nom}.");
                (a.CommercialId, a.CommercialNom) = (commercial.Id, commercial.Nom);
                foreach (var projetId in await db.Liens.Where(l => l.AffaireId == id && l.Type == TypesPiece.Projet).Select(l => l.CibleId).ToListAsync())
                    if (await statutProjets.DefinirCommercialAsync(projetId, commercial.Id, commercial.Nom) is { } refus)
                        Tracer(db, a, null, $"Commercial du projet lié non aligné : {refus}");
            }
            Ecrire(a, s, user);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---------- Pipeline : statut à la main, perte

        g.MapPost("/{id:guid}/statut", async (Guid id, SaisieStatutAffaire s, HttpContext http, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas faire avancer cette affaire.");
            var cible = Net(s.Statut) ?? "";
            if (cible == a.Statut) return Results.NoContent();
            var lecture = (await PiecesAffaires.Creer(http.RequestServices).LireAsync([a])).Single();
            if (Pipeline.RefusManuel(a.Statut, cible, lecture.Etat) is { } refus) return Conflit(refus);
            var avant = a.Statut;
            Pipeline.Appliquer(a, cible, Aujourdhui);
            db.Activites.Add(new ActiviteCommerciale
            {
                Type = TypesActivite.ChangementStatut, AffaireId = a.Id, FicheId = a.FicheId, AuteurId = user.UserId(), AuteurNom = user.UserName(),
                Contenu = $"Statut : {Pipeline.Libelle(avant)} → {Pipeline.Libelle(cible)}.",
            });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Clôture « ratée » : motif obligatoire (liste réglable), concurrent choisi ou créé à la volée.
        g.MapPost("/{id:guid}/perte", async (Guid id, SaisiePerte s, HttpContext http, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas clore cette affaire.");
            var erreurs = new Dictionary<string, string[]>();
            var motif = Net(s.Motif);
            if (motif is null || !await db.Listes.AnyAsync(l => l.Type == TypesListe.MotifPerte && l.Code == motif && (l.Actif || l.Code == a.MotifPerte)))
                erreurs["motif"] = ["Indiquez le motif de la perte."];
            foreach (var (champ, valeur, max, libelle) in new[]
            {
                ("detail", s.Detail, 500, "La précision du motif"), ("produitPerdu", s.ProduitPerdu, 150, "Le produit perdu"),
                ("justificatif", s.Justificatif, 500, "Le justificatif"), ("observations", s.Observations, 2000, "Les observations"),
                ("concurrentNom", s.ConcurrentNom, 150, "Le nom du concurrent"),
            })
                if ((Net(valeur)?.Length ?? 0) > max) erreurs[champ] = [$"{libelle} compte {max} caractères au plus."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            var lecture = (await PiecesAffaires.Creer(http.RequestServices).LireAsync([a])).Single();
            if (Pipeline.RefusPerte(lecture.Etat) is { } refus) return Conflit(refus);

            Concurrent? concurrent = null;
            if (s.ConcurrentId is { } cid)
            {
                concurrent = await db.Concurrents.FirstOrDefaultAsync(c => c.Id == cid);
                if (concurrent is null) return Conflit("Concurrent inconnu.");
            }
            else if (Net(s.ConcurrentNom) is { } nomConcurrent)
            {
                var cle = nomConcurrent.ToLower();
                concurrent = await db.Concurrents.FirstOrDefaultAsync(c => c.Nom.ToLower() == cle);
                if (concurrent is null)
                {
                    concurrent = new Concurrent { Nom = nomConcurrent };
                    db.Concurrents.Add(concurrent);
                }
            }
            Pipeline.Perdre(a, motif!, Net(s.Detail), concurrent?.Id, Net(s.ProduitPerdu), Net(s.Justificatif), Net(s.Observations), Aujourdhui);
            db.Activites.Add(new ActiviteCommerciale
            {
                Type = TypesActivite.ChangementStatut, AffaireId = a.Id, FicheId = a.FicheId, AuteurId = user.UserId(), AuteurNom = user.UserName(),
                Contenu = $"Affaire ratée{(concurrent is null ? "" : $", retenue par {concurrent.Nom}")}.",
            });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return Conflit("Ce concurrent vient d'être créé par une autre personne : choisissez-le dans la liste."); }
            return Results.NoContent();
        });

        // ---------- Comptes rendus et prochaine action

        g.MapGet("/{id:guid}/activites", async (Guid id, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            if (!await perimetre.Affaires(user).AnyAsync(x => x.Id == id)) return Results.NotFound();
            return Results.Ok(await db.Activites.AsNoTracking().Where(x => x.AffaireId == id).OrderByDescending(x => x.Date)
                .Select(x => new { id = x.Id, type = x.Type, date = x.Date, contenu = x.Contenu, auteurNom = x.AuteurNom }).ToListAsync());
        });

        // Compte rendu (aussi dans la chronologie de la fiche) ; la prochaine action, facultative, remplace la précédente (règle d'Accroch').
        g.MapPost("/{id:guid}/activites", async (Guid id, SaisieActiviteAffaire s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var ecrire = PeutModifier(user, a);
            if (!ecrire && !EstTechnicien(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas écrire dans la chronologie de cette affaire.");
            var action = Net(s.ProchaineAction);
            if (action is not null && !ecrire) return RefusEntite.Refuser("La prochaine action se fixe par le commercial de l'affaire.");
            var erreurs = new Dictionary<string, string[]>();
            var type = s.Type ?? TypesActivite.Note;
            if (!TypesSaisis.Contains(type)) erreurs["type"] = ["Type de compte rendu inconnu."];
            var contenu = (s.Contenu ?? "").Trim();
            if (contenu.Length < 2) erreurs["contenu"] = ["Écrivez le compte rendu."];
            else if (contenu.Length > 4000) erreurs["contenu"] = ["Le compte rendu compte 4000 caractères au plus."];
            var date = s.Date?.ToUniversalTime() ?? DateTime.UtcNow;
            if (date > DateTime.UtcNow.AddMinutes(5)) erreurs["date"] = ["La date ne peut pas être dans le futur."];
            if (action is { Length: > 300 }) erreurs["prochaineAction"] = ["La prochaine action compte 300 caractères au plus."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            var activite = new ActiviteCommerciale { Type = type, Date = date, Contenu = contenu, AffaireId = id, FicheId = a.FicheId, AuteurId = user.UserId(), AuteurNom = user.UserName() };
            db.Activites.Add(activite);
            if (action is not null) (a.ProchaineAction, a.ProchaineActionDate) = (action, s.ProchaineActionDate);
            a.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = activite.Id });
        });

        // Prochaine action : fixée, ou effacée (action faite) quand le texte est vide.
        g.MapPut("/{id:guid}/prochaine-action", async (Guid id, SaisieProchaineAction s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas modifier cette affaire.");
            var action = Net(s.Action);
            if (action is { Length: > 300 }) return Results.ValidationProblem(new Dictionary<string, string[]> { ["action"] = ["La prochaine action compte 300 caractères au plus."] });
            if (action is not null && a.Statut == StatutsAffaire.Ratee)
                return Conflit("Une affaire ratée n'a plus de prochaine action.");
            (a.ProchaineAction, a.ProchaineActionDate) = (action, action is null ? null : s.Date);
            a.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---------- Étude et offre (technicien d'étude compris)

        g.MapPut("/{id:guid}/etude", async (Guid id, SaisieEtude s, CommercialDbContext db, Perimetre perimetre, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var ecrire = PeutModifier(user, a);
            if (!ecrire && !EstTechnicien(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas modifier l'étude de cette affaire.");
            var erreurs = new Dictionary<string, string[]>();
            if (Net(s.PlanArchiFormat) is { Length: > 40 }) erreurs["planArchiFormat"] = ["Le format compte 40 caractères au plus."];
            if (Net(s.PlanBAFormat) is { Length: > 40 }) erreurs["planBAFormat"] = ["Le format compte 40 caractères au plus."];
            var unite = Net(s.DevisUnite)?.ToLowerInvariant();
            if (unite is not null && !Unites.Contains(unite)) erreurs["devisUnite"] = ["Unité du devis : ml ou m2."];
            string? technicienNom = a.TechnicienNom;
            if (s.TechnicienId != a.TechnicienId)
            {
                if (!ecrire) return RefusEntite.Refuser("Le technicien d'étude se désigne par le commercial de l'affaire.");
                if (s.TechnicienId is { } tid)
                {
                    var t = (await utilisateurs.ParQualiteAsync(Droits.QualiteIngenieur)).FirstOrDefault(u => u.Id == tid);
                    if (t is null) erreurs["technicienId"] = ["Le technicien d'étude est un ingénieur actif."];
                    else technicienNom = t.Nom;
                }
                else technicienNom = null;
            }
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            if (s.TechnicienId != a.TechnicienId) Tracer(db, a, user, s.TechnicienId is null ? "Technicien d'étude retiré." : $"Technicien d'étude : {technicienNom}.");
            a.PlanArchiRecu = s.PlanArchiRecu;
            a.PlanArchiFormat = Net(s.PlanArchiFormat);
            a.PlanBARecu = s.PlanBARecu;
            a.PlanBAFormat = Net(s.PlanBAFormat);
            a.OptimisationEtude = s.OptimisationEtude;
            a.EtudeComparative = s.EtudeComparative;
            a.EtudeParasismique = s.EtudeParasismique;
            a.PlanDePose = s.PlanDePose;
            a.PriseDeCotes = s.PriseDeCotes;
            a.DevisUnite = unite;
            (a.TechnicienId, a.TechnicienNom) = (s.TechnicienId, s.TechnicienId is null ? null : technicienNom);
            a.DebutEtude = s.DebutEtude;
            a.DateOffre = s.DateOffre;
            a.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---------- Demande d'étude (D8) : avis à qui affecte les ingénieurs ; l'ingénieur crée le projet depuis l'affaire.

        g.MapPost("/{id:guid}/demande-etude", async (Guid id, SaisieDemandeEtude s, CommercialDbContext db, Perimetre perimetre, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas demander l'étude de cette affaire.");
            if (a.Statut == StatutsAffaire.Ratee) return Conflit("Cette affaire est ratée : rouvrez-la avant de demander l'étude.");
            var commentaire = Net(s.Commentaire);
            if (commentaire is { Length: > 1000 }) return Results.ValidationProblem(new Dictionary<string, string[]> { ["commentaire"] = ["Le commentaire compte 1000 caractères au plus."] });
            var client = await db.Fiches.Where(f => f.Id == a.FicheId).Select(f => f.RaisonSociale).FirstAsync();
            var relance = a.EtudeDemandeeLe is not null;
            a.EtudeDemandeeLe = DateTime.UtcNow;
            a.UpdatedAt = DateTime.UtcNow;
            Tracer(db, a, user, $"{(relance ? "Étude demandée de nouveau" : "Étude demandée")} aux ingénieurs{(commentaire is null ? "." : $" : {commentaire}")}");
            await db.SaveChangesAsync();
            await avis.AvertirDetenteursAsync(Droits.EtudesAffectation, GenresAvis.AValider, $"Étude demandée : {a.Code}",
                $"{client} · {a.Projet}{(commentaire is null ? "" : $" · {commentaire}")} (demandé par {user.UserName()}).",
                $"/projets?nouveau=1&affaire={a.Id}", a.Entite, user.UserName());
            return Results.NoContent();
        });

        // Données de l'affaire pour préremplir le projet créé par l'ingénieur (D8) : ouvertes à qui affecte les ingénieurs, après la demande.
        g.MapGet("/{id:guid}/demande-etude", async (Guid id, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (a is null && user.Peut(Droits.EtudesAffectation))
            {
                a = await db.Affaires.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EtudeDemandeeLe != null);
                if (a is not null && !user.VoitEntite(a.Entite)) a = null;
            }
            if (a is null) return Results.NotFound();
            var fiche = await db.Fiches.AsNoTracking().FirstAsync(f => f.Id == a.FicheId);
            return Results.Ok(new
            {
                affaireId = a.Id, code = a.Code, entite = a.Entite, clientId = fiche.PartenaireId, client = fiche.RaisonSociale, ficheId = fiche.Id,
                libelle = a.Projet, ville = a.Ville, adresse = a.Adresse, surface = a.Surface, commercialId = a.CommercialId, commercialNom = a.CommercialNom,
                architecteId = a.ArchitecteId, betId = a.BetId, bctId = a.BctId, maitreOuvrageId = a.MaitreOuvrageId, etudeDemandeeLe = a.EtudeDemandeeLe,
            });
        });

        // ---------- Liens et pièces

        // Pièces qui peuvent se lier : projets, devis et commandes de vente du client et de la société de l'affaire, pas encore liés (côté serveur).
        g.MapGet("/{id:guid}/candidats", async (Guid id, CommercialDbContext db, Perimetre perimetre, IProjetsLookup projets, ICarnetVentes ventes,
            IEnumerable<IPiecesAffaire> sources, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas lier de pièce à cette affaire.");
            var partenaire = await db.Fiches.Where(f => f.Id == a.FicheId).Select(f => f.PartenaireId).FirstAsync();
            if (partenaire is not { } pid) return Results.Ok(new { rattachee = false, projets = Array.Empty<object>(), devisVente = Array.Empty<object>(), commandes = Array.Empty<object>() });
            var lies = await db.Liens.AsNoTracking().Select(l => l.CibleId).ToListAsync();
            var dejaLies = lies.ToHashSet();
            var listeProjets = (await projets.ParClientAsync(pid)).Where(p => p.Entite == a.Entite && !dejaLies.Contains(p.Id))
                .Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle, ville = p.Ville, statut = p.Statut, surface = p.Dalles.Sum(d => d.Surface) });
            var toutes = await ventes.CommandesAsync(null, pid, a.Entite);
            var commandes = toutes.Where(c => c.Etat != "annule" && !dejaLies.Contains(c.Id) && (c.DevisId is null || !dejaLies.Contains(c.DevisId.Value)))
                .Select(c => new { id = c.Id, numero = c.Numero, date = c.Date, totalHT = c.TotalHT, devisId = c.DevisId }).ToList();
            // Devis de vente : pas déjà liés, ni suivis par le lien de leur commande (pas de double compte, même règle que le lien).
            var devisDesCommandesLiees = toutes.Where(c => c.DevisId is not null && dejaLies.Contains(c.Id)).Select(c => c.DevisId!.Value).ToHashSet();
            var negoce = sources.FirstOrDefault(x => x.Source == SourcesPieces.Negoce);
            var devisVente = (negoce is null ? [] : await negoce.DevisDuClientAsync(pid, a.Entite))
                .Where(d => !dejaLies.Contains(d.Id) && !devisDesCommandesLiees.Contains(d.Id))
                .Select(d => new { id = d.Id, numero = d.Numero, etat = d.Etat, totalHT = d.MontantHT, signeLe = d.EnvoyeLe }).ToList();
            return Results.Ok(new { rattachee = true, projets = listeProjets, devisVente, commandes });
        });

        g.MapGet("/{id:guid}/pieces", async (Guid id, HttpContext http, Perimetre perimetre, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var lecture = (await PiecesAffaires.Creer(http.RequestServices).LireAsync([a])).Single();
            return Results.Ok(new { pieces = Etat(lecture.Etat), liens = await LiensAsync(lecture, user, fichiers) });
        });

        // Lien vers un projet, un devis ou une commande de vente : même client et même société que l'affaire, une seule affaire par pièce.
        // Qui affecte les ingénieurs lie aussi le projet qu'il crée depuis une demande d'étude (D8) ; le commercial en est averti.
        g.MapPost("/{id:guid}/liens", async (Guid id, SaisieLien s, HttpContext http, CommercialDbContext db, Perimetre perimetre, IProjetsLookup projets,
            IEnumerable<IPiecesAffaire> sources, IProjetsStatut statutProjets, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            var parEtude = false;
            if ((a is null || !PeutModifier(user, a)) && s.Type == TypesPiece.Projet && user.Peut(Droits.EtudesAffectation)
                && (a ?? await db.Affaires.FirstOrDefaultAsync(x => x.Id == id)) is { EtudeDemandeeLe: not null } etudiee && user.VoitEntite(etudiee.Entite))
                (a, parEtude) = (etudiee, true);
            if (a is null) return Results.NotFound();
            if (!parEtude && !PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas lier de pièce à cette affaire.");
            if (s.CibleId is not { } cible || s.Type is not (TypesPiece.Projet or TypesPiece.DevisVente or TypesPiece.CommandeVente))
                return Conflit("Choisissez un projet, un devis de vente ou une commande de vente.");
            var partenaire = await db.Fiches.Where(f => f.Id == a.FicheId).Select(f => f.PartenaireId).FirstAsync();
            if (partenaire is null) return Conflit("Ce prospect n'est pas encore un client de PROGIX : rattachez sa fiche avant de lier une pièce.");
            if (await db.Liens.AsNoTracking().Where(l => l.Type == s.Type && l.CibleId == cible).Select(l => (Guid?)l.AffaireId).FirstOrDefaultAsync() is { } autre)
            {
                if (autre == id) return Conflit("Cette pièce est déjà liée à cette affaire.");
                var code = await db.Affaires.Where(x => x.Id == autre).Select(x => x.Code).FirstOrDefaultAsync();
                return Conflit($"Cette pièce est déjà liée à l'affaire {code} : une pièce n'est liée qu'à une seule affaire.");
            }

            string numero, libelle;
            if (s.Type == TypesPiece.Projet)
            {
                var p = await projets.ProjetAsync(cible);
                if (p is null || p.Supprime || !user.VoitEntite(p.Entite)) return Conflit("Projet introuvable.");
                if (p.ClientId != partenaire) return Conflit("Ce projet est celui d'un autre client : une affaire ne lie que les pièces de son client.");
                if (p.Entite != a.Entite)
                    return Conflit($"Ce projet relève de {RefusEntite.Libelle(p.Entite)} et l'affaire de {RefusEntite.Libelle(a.Entite)} : une affaire ne lie que les pièces de sa société.");
                (numero, libelle) = (p.Code, p.Libelle);
            }
            else
            {
                var negoce = sources.FirstOrDefault(x => x.Source == SourcesPieces.Negoce);
                var pieces = negoce is null ? [] : await negoce.PiecesAsync([cible]);
                var piece = pieces.FirstOrDefault(x => x.Id == cible && x.Type == s.Type);
                if (piece is null) return Conflit(s.Type == TypesPiece.DevisVente ? "Devis de vente introuvable." : "Commande de vente introuvable.");
                if (!user.VoitEntite(piece.Entite)) return Conflit("Pièce introuvable.");
                if (piece.ClientId != partenaire) return Conflit("Cette pièce est celle d'un autre client : une affaire ne lie que les pièces de son client.");
                if (piece.Entite != a.Entite)
                    return Conflit($"Cette pièce relève de {RefusEntite.Libelle(piece.Entite)} et l'affaire de {RefusEntite.Libelle(a.Entite)} : une affaire ne lie que les pièces de sa société.");
                // Une commande issue d'un devis déjà lié (ou un devis dont la commande est liée) ne se lie pas à une autre affaire : pas de double compte.
                var proches = s.Type == TypesPiece.CommandeVente
                    ? (piece.CibleId != piece.Id ? new[] { piece.CibleId } : [])
                    : pieces.Where(x => x.Type == TypesPiece.CommandeVente && x.CibleId == cible).Select(x => x.Id).ToArray();
                if (proches.Length > 0 && await db.Liens.AsNoTracking().Where(l => proches.Contains(l.CibleId)).Select(l => (Guid?)l.AffaireId).FirstOrDefaultAsync() is { } liee)
                {
                    if (liee == id) return Conflit(s.Type == TypesPiece.CommandeVente ? "Le devis de cette commande est déjà lié à cette affaire : la commande y est lue d'office." : "La commande de ce devis est déjà liée à cette affaire.");
                    var code = await db.Affaires.Where(x => x.Id == liee).Select(x => x.Code).FirstOrDefaultAsync();
                    return Conflit($"Cette vente est déjà suivie par l'affaire {code} : une pièce n'est liée qu'à une seule affaire.");
                }
                (numero, libelle) = (piece.Numero, s.Type == TypesPiece.DevisVente ? "Devis de vente" : "Commande de vente");
            }

            db.Liens.Add(new LienAffaire { AffaireId = id, Type = s.Type, CibleId = cible, Numero = numero, Libelle = libelle, LiePar = user.UserName() });
            Tracer(db, a, user, $"Pièce liée : {(s.Type == TypesPiece.Projet ? "projet" : libelle.ToLowerInvariant())} {numero}{(s.Type == TypesPiece.Projet ? $" ({libelle})" : "")}.");
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return Conflit("Cette pièce vient d'être liée à une autre affaire."); }

            // D2 : le projet lié prend le commercial de l'affaire.
            if (s.Type == TypesPiece.Projet && await statutProjets.DefinirCommercialAsync(cible, a.CommercialId, a.CommercialNom) is { } refus)
            {
                Tracer(db, a, null, $"Commercial du projet {numero} non aligné : {refus}");
                await db.SaveChangesAsync();
            }
            if (a.Statut != StatutsAffaire.Ratee) await PiecesAffaires.Creer(http.RequestServices).RecalculerAsync([a]);
            if (parEtude && a.CommercialId is { } commercial && commercial != user.UserId())
                await avis.AvertirAsync([commercial], GenresAvis.Affecte, $"Projet lié : {a.Code}",
                    $"Le projet {numero} ({libelle}) a été créé depuis la demande d'étude et lié à l'affaire par {user.UserName()}.",
                    $"/commercial/affaires/{a.Id}", a.Entite, user.UserName());
            return Results.Ok(new { statut = a.Statut });
        });

        // Retrait d'un lien : la pièce ne compte plus ; le statut est recalculé d'après les liens restants.
        g.MapDelete("/{id:guid}/liens/{lienId:guid}", async (Guid id, Guid lienId, HttpContext http, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutModifier(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas retirer de pièce de cette affaire.");
            var lien = await db.Liens.FirstOrDefaultAsync(l => l.Id == lienId && l.AffaireId == id);
            if (lien is null) return Results.NotFound();
            db.Liens.Remove(lien);
            Tracer(db, a, user, $"Lien retiré : {lien.Numero ?? lien.Type}.");
            await db.SaveChangesAsync();
            if (a.Statut != StatutsAffaire.Ratee) await PiecesAffaires.Creer(http.RequestServices).RecalculerAsync([a]);
            return Results.Ok(new { statut = a.Statut });
        });

        // D8 : devis signé et cacheté par le client, d'un projet lié à l'affaire, servi par le contrat des fichiers (sans le droit Devis).
        g.MapGet("/{id:guid}/pieces/{devisId:guid}/pdf", async (Guid id, Guid devisId, HttpContext http, Perimetre perimetre, IFichiersContenu fichiers, ClaimsPrincipal user) =>
        {
            var a = await perimetre.Affaires(user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var lecture = (await PiecesAffaires.Creer(http.RequestServices).LireAsync([a])).Single();
            var devis = lecture.Liens.Where(l => l.Lien.Type == TypesPiece.Projet && l.Etat == EtatsLien.Actif).SelectMany(l => l.Pieces)
                .FirstOrDefault(p => p.Id == devisId && p.Type == TypesPiece.Devis && (VoitBrouillons(user) || p.Etat != "brouillon"));
            if (devis is null) return Results.NotFound(new { message = "Ce devis n'appartient à aucun projet lié à l'affaire." });
            if (await PiecesAffaires.DevisSigneAsync(fichiers, devisId) is not { } fichier)
                return Results.NotFound(new { message = "Aucun devis signé et cacheté par le client n'a été déposé pour ce devis." });
            return Results.File(fichier.Contenu, fichier.TypeContenu, fichier.Nom);
        });

        // ---------- Livraisons prévues (HT, par mois) d'une affaire accrochée : TC de l'affaire, direction et logistique (droit carnet).

        g.MapGet("/{id:guid}/livraisons-prevues", async (Guid id, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await AffairesDuCarnet(db, perimetre, user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            return Results.Ok(new
            {
                peutModifier = PeutPrevoir(user, a),
                lignes = await db.LivraisonsPrevues.AsNoTracking().Where(x => x.AffaireId == id).OrderBy(x => x.Annee).ThenBy(x => x.Mois)
                    .Select(x => new { annee = x.Annee, mois = x.Mois, montant = x.Montant }).ToListAsync(),
            });
        });

        g.MapPut("/{id:guid}/livraisons-prevues", async (Guid id, SaisiePrevisions s, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var a = await AffairesDuCarnet(db, perimetre, user).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (!PeutPrevoir(user, a)) return RefusEntite.Refuser("Vous ne pouvez pas modifier les prévisions de livraison de cette affaire.");
            if (!StatutsAffaire.Gagnes.Contains(a.Statut)) return Conflit("Les livraisons se prévoient pour une affaire accrochée.");
            var lignes = s.Lignes ?? [];
            if (lignes.FirstOrDefault(l => l.Mois is < 1 or > 12 || l.Annee is < 2000 or > 2100) is { } invalide)
                return Conflit($"Mois invalide : {invalide.Mois:00}/{invalide.Annee}.");
            if (lignes.Any(l => l.Montant is < 0)) return Conflit("Une prévision de livraison ne peut pas être négative.");
            if (lignes.GroupBy(l => (l.Annee, l.Mois)).Any(x => x.Count() > 1)) return Conflit("Un même mois est saisi deux fois.");
            var existantes = await db.LivraisonsPrevues.Where(x => x.AffaireId == id).ToListAsync();
            foreach (var l in lignes)
            {
                var e = existantes.FirstOrDefault(x => x.Annee == l.Annee && x.Mois == l.Mois);
                if (l.Montant is not > 0)
                {
                    if (e is not null) db.LivraisonsPrevues.Remove(e);
                    continue;
                }
                if (e is null) db.LivraisonsPrevues.Add(new LivraisonPrevue { AffaireId = id, Annee = l.Annee, Mois = l.Mois, Montant = Math.Round(l.Montant.Value, 2) });
                else { e.Montant = Math.Round(l.Montant.Value, 2); e.UpdatedAt = DateTime.UtcNow; }
            }
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    // ---------- Aides

    /// <summary>Écrire sur une affaire : droit « com_affaires » en modification, et pour un technico-commercial seulement sur ses affaires.</summary>
    internal static bool PeutModifier(ClaimsPrincipal u, Affaire a) =>
        u.Peut(Droits.ComAffaires, Droits.Modification) && (!Perimetre.LimiteAuPortefeuille(u) || a.CommercialId == u.UserId());

    /// <summary>Technicien d'étude de l'affaire : il écrit l'étude et l'offre et les comptes rendus, sans autre droit.</summary>
    internal static bool EstTechnicien(ClaimsPrincipal u, Affaire a) => a.TechnicienId is { } t && t == u.UserId();

    /// <summary>Brouillons de devis : masqués à qui n'a pas le droit Devis (le technico-commercial ne les voit jamais, D8).</summary>
    internal static bool VoitBrouillons(ClaimsPrincipal u) => u.Peut(Droits.Devis);

    /// <summary>Prévisions de livraison : droit carnet en modification, et pour un technico-commercial seulement sur ses affaires.</summary>
    internal static bool PeutPrevoir(ClaimsPrincipal u, Affaire a) =>
        u.Peut(Droits.ComCarnet, Droits.Modification) && (!Perimetre.LimiteAuPortefeuille(u) || a.CommercialId == u.UserId());

    /// <summary>Affaires du carnet : toutes (société filtrée) avec le droit carnet hors portefeuille (logistique), sinon le périmètre des affaires.</summary>
    internal static IQueryable<Affaire> AffairesDuCarnet(CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal u)
    {
        if (!u.Peut(Droits.ComCarnet) || Perimetre.LimiteAuPortefeuille(u)) return perimetre.Affaires(u);
        var q = db.Affaires.AsQueryable();
        return u.EntiteImposee() is { } e ? q.Where(a => a.Entite == e) : q;
    }

    private static void Tracer(CommercialDbContext db, Affaire a, ClaimsPrincipal? user, string contenu) =>
        db.Activites.Add(new ActiviteCommerciale
        {
            Type = TypesActivite.Note, Contenu = contenu, AffaireId = a.Id, FicheId = a.FicheId, AuteurId = user?.UserId(), AuteurNom = user?.UserName() ?? PiecesAffaires.Auteur,
        });

    private static object Etat(Pipeline.EtatPieces e) => new
    {
        aLiens = e.ALiens, niveau = e.Niveau, remisLe = e.RemisLe, accrocheeLe = e.AccrocheeLe, accrochee = e.Accrochee, concretisee = e.Concretisee,
        commandes = e.Commandes.Count, livrees = e.Commandes.Count(c => c.Livree),
    };

    /// <summary>Liens lus, tels que l'écran les affiche ; les brouillons de devis sont masqués à qui n'a pas le droit Devis.</summary>
    private static async Task<List<object>> LiensAsync(PiecesAffaires.Lecture lecture, ClaimsPrincipal user, IFichiersLookup fichiers)
    {
        var brouillons = VoitBrouillons(user);
        var liste = new List<object>();
        foreach (var l in lecture.Liens)
        {
            var pieces = new List<object>();
            foreach (var p in l.Pieces.Where(p => brouillons || p.Etat != "brouillon"))
            {
                var signe = p.Type == TypesPiece.Devis && p.Etat == "valide" && await fichiers.NombreAsync(IDevisDocuments.ContexteSigne, p.Id) > 0;
                pieces.Add(new
                {
                    source = p.Source, type = p.Type, id = p.Id, numero = p.Numero, version = p.Version, etat = p.Etat, montantHT = p.MontantHT, montantTTC = p.MontantTTC,
                    envoyeLe = p.EnvoyeLe, valideLe = p.ValideLe, devisSigne = signe,
                });
            }
            liste.Add(new
            {
                id = l.Lien.Id, type = l.Lien.Type, cibleId = l.Lien.CibleId, numero = l.Lien.Numero, libelle = l.Lien.Libelle, liePar = l.Lien.LiePar, lieLe = l.Lien.CreatedAt,
                etat = l.Etat,
                projet = l.Projet is { } p2 ? new { code = p2.Code, libelle = p2.Libelle, ville = p2.Ville, statut = p2.Statut, supprime = p2.Supprime } : null,
                commande = l.Commande is { } c ? new { netHT = c.NetHT, totalTTC = c.TotalTTC, premiereValidation = c.PremiereValidation, dalles = c.DallesCommandees.Count } : null,
                livraisons = l.Livraisons is { } v ? new { livreHT = v.LivreHT, factureHT = v.FactureHT, dallesLivrees = v.DallesLivrees.Count } : null,
                pieces,
                commandesVente = l.CommandesVente.Select(c => new { id = c.Id, numero = c.Numero, etat = c.Etat, date = c.Date, totalHT = c.TotalHT, livreHT = c.LivreHT, factureHT = c.FactureHT, entierementLivree = c.EntierementLivree }),
            });
        }
        return liste;
    }

    /// <summary>Affaire telle que l'écran la reçoit : coordonnées du décideur masquées sans « com_coordonnees ».</summary>
    private static object Vue(Affaire a, ClaimsPrincipal user) => new
    {
        id = a.Id, code = a.Code, entite = a.Entite, ficheId = a.FicheId, commercialId = a.CommercialId, commercialNom = a.CommercialNom, projet = a.Projet,
        typeProjet = a.TypeProjet, ville = a.Ville, adresse = a.Adresse, surface = a.Surface, caEstime = a.CaEstime, produits = a.Produits, source = a.Source,
        statut = a.Statut, dateAppelOffre = a.DateAppelOffre, dateDebutLivraison = a.DateDebutLivraison, observationsMarche = a.ObservationsMarche,
        maitreOuvrageId = a.MaitreOuvrageId, architecteId = a.ArchitecteId, betId = a.BetId, bctId = a.BctId,
        decideurNom = a.DecideurNom, decideurFonction = a.DecideurFonction, decideurTelephone = Coord(user, a.DecideurTelephone), decideurEmail = Coord(user, a.DecideurEmail),
        planArchiRecu = a.PlanArchiRecu, planArchiFormat = a.PlanArchiFormat, planBARecu = a.PlanBARecu, planBAFormat = a.PlanBAFormat,
        optimisationEtude = a.OptimisationEtude, etudeComparative = a.EtudeComparative, etudeParasismique = a.EtudeParasismique, planDePose = a.PlanDePose,
        priseDeCotes = a.PriseDeCotes, devisUnite = a.DevisUnite, technicienId = a.TechnicienId, technicienNom = a.TechnicienNom, debutEtude = a.DebutEtude,
        dateOffre = a.DateOffre, etudeDemandeeLe = a.EtudeDemandeeLe, prochaineAction = a.ProchaineAction, prochaineActionDate = a.ProchaineActionDate,
        dateAccroche = a.DateAccroche, dateCloture = a.DateCloture, motifPerte = a.MotifPerte, motifPerteDetail = a.MotifPerteDetail, produitPerdu = a.ProduitPerdu,
        justificatifPerte = a.JustificatifPerte, concurrentId = a.ConcurrentId, observationsTC = a.ObservationsTC, recalculeLe = a.RecalculeLe,
        creeLe = a.CreatedAt, modifieLe = a.UpdatedAt,
    };

    /// <summary>
    /// Contrôle de la saisie d'une affaire : projet obligatoire, source et produits pris dans les listes réglables, prescripteurs parmi les
    /// partenaires (tout type, D12), montants positifs, longueurs des colonnes. Les coordonnées masquées du décideur ne sont pas contrôlées.
    /// </summary>
    internal static async Task<Dictionary<string, string[]>> ValiderAsync(CommercialDbContext db, SaisieAffaire s, IPartenairesLookup partenaires, Affaire? actuelle,
        ClaimsPrincipal user)
    {
        var e = new Dictionary<string, string[]>();
        var projet = Net(s.Projet);
        if (projet is null || projet.Length < 2) e["projet"] = ["Le nom du projet est obligatoire."];
        else if (projet.Length > 200) e["projet"] = ["Le nom du projet compte 200 caractères au plus."];
        var listes = await db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.Source || l.Type == TypesListe.Produit).Select(l => new { l.Type, l.Code, l.Actif }).ToListAsync();
        if (Net(s.Source) is not { } source || !listes.Any(l => l.Type == TypesListe.Source && l.Code == source && (l.Actif || source == actuelle?.Source)))
            e["source"] = ["Choisissez la source de l'affaire."];
        if ((s.Produits ?? []).Any(p => !listes.Any(l => l.Type == TypesListe.Produit && l.Code == p && (l.Actif || actuelle?.Produits.Contains(p) == true))))
            e["produits"] = ["Produit inconnu."];
        if (s.Surface is < 0) e["surface"] = ["La surface ne peut pas être négative."];
        if (s.CaEstime is < 0) e["caEstime"] = ["Le CA estimé ne peut pas être négatif."];
        var prescripteurs = new[] { s.MaitreOuvrageId, s.ArchitecteId, s.BetId, s.BctId }.OfType<Guid>().Distinct().ToList();
        if (prescripteurs.Count > 0)
        {
            var connus = await partenaires.NomsAsync(prescripteurs);
            foreach (var (champ, valeur) in new[] { ("maitreOuvrageId", s.MaitreOuvrageId), ("architecteId", s.ArchitecteId), ("betId", s.BetId), ("bctId", s.BctId) })
                if (valeur is { } v && !connus.ContainsKey(v)) e[champ] = ["Prescripteur inconnu."];
        }
        // Une coordonnée existante cachée à la personne ne change pas (Masquage.AEnregistrer) : elle n'est pas contrôlée.
        var telephoneMasque = Masquage.EstMasquee(user, actuelle?.DecideurTelephone);
        var emailMasque = Masquage.EstMasquee(user, actuelle?.DecideurEmail);
        if (Net(s.DecideurEmail) is { } mail && (mail.Length > 200 || !mail.Contains('@')) && !emailMasque) e["decideurEmail"] = ["Adresse e-mail invalide."];
        if (Net(s.DecideurTelephone) is { Length: > 40 } && !telephoneMasque) e["decideurTelephone"] = ["Le téléphone compte 40 caractères au plus."];
        foreach (var (champ, valeur, max, libelle) in new[]
        {
            ("typeProjet", s.TypeProjet, 100, "Le type de projet"), ("ville", s.Ville, 100, "La ville"), ("adresse", s.Adresse, 300, "L'adresse"),
            ("observationsMarche", s.ObservationsMarche, 2000, "Les observations du marché"), ("decideurNom", s.DecideurNom, 150, "Le nom du décideur"),
            ("decideurFonction", s.DecideurFonction, 100, "La fonction du décideur"),
        })
            if ((Net(valeur)?.Length ?? 0) > max) e[champ] = [$"{libelle} compte {max} caractères au plus."];
        return e;
    }

    /// <summary>
    /// Écrit la saisie sur l'affaire. Coordonnées du décideur : la nouvelle valeur seulement pour qui les voit, ou si l'ancienne était vide
    /// (<see cref="Masquage.AEnregistrer"/>).
    /// </summary>
    internal static void Ecrire(Affaire a, SaisieAffaire s, ClaimsPrincipal user)
    {
        a.Projet = Net(s.Projet)!;
        a.TypeProjet = Net(s.TypeProjet);
        a.Ville = Net(s.Ville);
        a.Adresse = Net(s.Adresse);
        a.Surface = s.Surface;
        a.CaEstime = s.CaEstime;
        a.Produits = (s.Produits ?? []).Distinct().ToList();
        a.Source = Net(s.Source)!;
        a.DateAppelOffre = s.DateAppelOffre;
        a.DateDebutLivraison = s.DateDebutLivraison;
        a.ObservationsMarche = Net(s.ObservationsMarche);
        a.MaitreOuvrageId = s.MaitreOuvrageId;
        a.ArchitecteId = s.ArchitecteId;
        a.BetId = s.BetId;
        a.BctId = s.BctId;
        a.DecideurNom = Net(s.DecideurNom);
        a.DecideurFonction = Net(s.DecideurFonction);
        a.DecideurTelephone = Net(Masquage.AEnregistrer(user, a.DecideurTelephone, Net(s.DecideurTelephone)));
        a.DecideurEmail = Net(Masquage.AEnregistrer(user, a.DecideurEmail, Net(s.DecideurEmail)));
        a.UpdatedAt = DateTime.UtcNow;
    }
}
