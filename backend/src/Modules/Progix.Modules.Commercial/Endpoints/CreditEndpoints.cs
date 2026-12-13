using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Crédit client, par société (décision D13) : ouvertures de compte (/api/commercial/ouvertures), demandes de plafond (/api/commercial/plafonds)
/// et leur synthèse par fiche (/api/commercial/credit). Les circuits sont dans <see cref="CircuitOuverture"/> et <see cref="CircuitPlafond"/>.
/// <list type="bullet">
/// <item>Chaque étape se juge par sa fonctionnalité (« com_ouverture_* », « com_plafond_* »), pas par le droit sur les fiches : la comptabilité
/// client saisit le code client avec « com_tiers » en consultation seulement.</item>
/// <item>Demander (ouverture ou plafond) : qui écrit sur la fiche, société visible par le compte, et pour un technico-commercial seulement chez la
/// société dont il est titulaire.</item>
/// <item>Une demande d'une société autre que celle du compte limité reste inexistante (404) ; l'ouvrir par son identifiant exige d'y avoir part
/// (demandeur, détenteur du droit de l'étape ou accès à la fiche).</item>
/// <item>Le plafond ne bloque rien (décision D5) : accordé, il met à jour les conditions de la société et alimente l'alerte de plafond (lot 10).</item>
/// </list>
/// Chaque point d'accès pose sa propre condition d'accès : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// </summary>
public static class CreditEndpoints
{
    internal record SaisieOuverture(Guid FicheId, string? Entite, string? Commentaire, Guid? PartenaireId, string? Type, bool? MalgreDoublonsProbables);
    internal record SaisieTraitement(string? Decision, string? Commentaire, string? Code);
    internal record SaisiePlafond(Guid FicheId, string? Entite, decimal? MontantDemande, string? ModaliteDemandee, string? Garantie, string? GarantieDetail, string? Motif);
    internal record SaisieAvis(string? Decision, string? Avis);
    internal record SaisieDecision(string? Decision, decimal? MontantAccorde, string? ModaliteAccordee, string? Conditions);

    public static void Map(IEndpointRouteBuilder app)
    {
        MapCredit(app.MapGroup("/api/commercial/credit").WithTags("Commercial : crédit").RequireAuthorization());
        MapOuvertures(app.MapGroup("/api/commercial/ouvertures").WithTags("Commercial : crédit").RequireAuthorization());
        MapPlafonds(app.MapGroup("/api/commercial/plafonds").WithTags("Commercial : crédit").RequireAuthorization());
    }

    // ---------- Synthèse par fiche et listes du formulaire

    private static void MapCredit(RouteGroupBuilder g)
    {
        g.MapGet("/options", (ClaimsPrincipal user) => Results.Ok(new
        {
            entiteParDefaut = Perimetre.SocieteParDefaut(user),
            societes = Entites.Labels.Where(e => user.VoitEntite(e.Key)).Select(e => new { code = e.Key, libelle = e.Value }),
            garanties = CircuitPlafond.ToutesGaranties.Select(c => new { code = c, libelle = CircuitPlafond.LibelleGarantie(c) }),
            peutDemander = user.Peut(Droits.ComTiers, Droits.Modification) || user.Peut(Droits.ComProspects, Droits.Modification),
        }));

        // Par société visible : plafond et code client en vigueur, ouverture de compte, demandes de plafond, et ce que la personne peut faire.
        g.MapGet("/fiches/{ficheId:guid}", async (Guid ficheId, CommercialDbContext db, Perimetre perimetre, IPartenairesLookup partenaires, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).AsNoTracking().FirstOrDefaultAsync(x => x.Id == ficheId);
            if (f is null) return Results.NotFound();
            var moi = user.UserId();
            var ecrit = FichesEndpoints.PeutEcrire(user, f) && !f.Archive;
            var conditions = await db.Conditions.AsNoTracking().Where(c => c.FicheId == ficheId).ToListAsync();
            var ouvertures = await db.Ouvertures.AsNoTracking().Where(o => o.FicheId == ficheId).ToListAsync();
            var plafonds = await db.DemandesPlafond.AsNoTracking().Where(d => d.FicheId == ficheId).OrderByDescending(d => d.CreatedAt).ToListAsync();
            var manques = await IdentiteAsync(partenaires, f);
            return Results.Ok(new
            {
                identiteManquante = manques,
                societes = Entites.Labels.Where(e => user.VoitEntite(e.Key)).Select(e =>
                {
                    var c = conditions.FirstOrDefault(x => x.Entite == e.Key);
                    var o = ouvertures.FirstOrDefault(x => x.Entite == e.Key);
                    var enCours = plafonds.Any(d => d.Entite == e.Key && CircuitPlafond.EnCours(d.Statut));
                    var titulaire = !Perimetre.LimiteAuPortefeuille(user) || c?.CommercialId == moi;
                    return new
                    {
                        entite = e.Key, libelle = e.Value,
                        conditions = new { plafondCredit = c?.PlafondCredit, plafondModalite = c?.PlafondModalite, codeClient = c?.CodeClient, compteOuvertLe = c?.CompteOuvertLe },
                        ouverture = o is null ? null : DetailOuverture(o, user),
                        demandesPlafond = plafonds.Where(d => d.Entite == e.Key).Select(d => DetailPlafond(d, user)),
                        droits = new
                        {
                            peutDemanderOuverture = ecrit && titulaire && manques.Count == 0 && CircuitOuverture.ErreurDemande(o, c?.CompteOuvertLe is not null, e.Value) is null,
                            peutDemanderPlafond = ecrit && titulaire && !enCours,
                        },
                    };
                }),
            });
        });
    }

    // ---------- Ouvertures de compte

    private static void MapOuvertures(RouteGroupBuilder g)
    {
        g.MapGet("/", async (Guid? ficheId, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            if (ficheId is null) return Results.Ok(new { items = Array.Empty<object>() });
            if (!await perimetre.Fiches(user).AnyAsync(f => f.Id == ficheId)) return Results.NotFound();
            var lignes = (await db.Ouvertures.AsNoTracking().Where(o => o.FicheId == ficheId).OrderBy(o => o.Entite).ToListAsync()).Where(o => user.VoitEntite(o.Entite));
            return Results.Ok(new { items = lignes.Select(o => DetailOuverture(o, user)) });
        });

        g.MapGet("/{id:guid}", async (Guid id, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var o = await db.Ouvertures.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (o is null || !user.VoitEntite(o.Entite)) return Results.NotFound();
            var voit = o.DemandeParId == user.UserId() || CircuitOuverture.EtapesATraiter.Any(e => user.Peut(CircuitOuverture.Fonctionnalite(e)!))
                || await perimetre.Fiches(user).AnyAsync(f => f.Id == o.FicheId);
            if (!voit) return Results.NotFound();
            var fiche = await db.Fiches.AsNoTracking().FirstAsync(f => f.Id == o.FicheId);
            return Results.Ok(new { ouverture = DetailOuverture(o, user), client = fiche.RaisonSociale, ficheId = fiche.Id });
        });

        // Demande d'ouverture : fiche identifiée (RC et IF), rattachée au partenaire au besoin (spécification 3.3), une demande à la fois par société.
        g.MapPost("/", async (SaisieOuverture s, CommercialDbContext db, Perimetre perimetre, IPartenairesEcriture ecriture, IPartenairesLookup partenaires,
            IEnumerable<IChiffreAffairesClients> chiffres, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == s.FicheId);
            if (f is null) return Results.NotFound();
            if (!FichesEndpoints.PeutEcrire(user, f)) return RefusEntite.Refuser("Vous ne pouvez pas demander l'ouverture d'un compte pour cette fiche.");
            if (f.Archive) return FichesEndpoints.Conflit("Cette fiche est archivée.");
            var entite = s.Entite ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(entite)) return FichesEndpoints.Conflit("Société inconnue.");
            if (user.RefusPiece(entite) is { } refusSociete) return refusSociete;
            if (await RefusPortefeuilleAsync(db, user, f.Id, entite) is { } refusPortefeuille) return refusPortefeuille;
            var commentaire = FichesEndpoints.Net(s.Commentaire);
            if ((commentaire?.Length ?? 0) > CircuitOuverture.LongueurMaxCommentaire)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["commentaire"] = [$"Le commentaire compte {CircuitOuverture.LongueurMaxCommentaire} caractères au plus."] });

            var societe = RefusEntite.Libelle(entite);
            var existante = await db.Ouvertures.FirstOrDefaultAsync(o => o.FicheId == f.Id && o.Entite == entite);
            var compteOuvert = await db.Conditions.AsNoTracking().AnyAsync(c => c.FicheId == f.Id && c.Entite == entite && c.CompteOuvertLe != null);
            if (CircuitOuverture.ErreurDemande(existante, compteOuvert, societe) is { } erreur) return FichesEndpoints.Conflit(erreur);
            var manques = await IdentiteAsync(partenaires, f);
            if (manques.Count > 0)
                return FichesEndpoints.Conflit($"Renseignez au moins le registre de commerce et l'identifiant fiscal dans la fiche avant de demander l'ouverture (manque : {string.Join(", ", manques)}).");

            // Premier déclencheur de rattachement (BUSINESS_RULES 15) : la demande passe par le partenaire, créé ou retrouvé sans doublon.
            if (f.PartenaireId is null)
            {
                var r = await new Rattachement(db, ecriture, partenaires, chiffres).RattacherAsync(f, s.PartenaireId, s.Type, s.MalgreDoublonsProbables == true, user.UserId(), user.UserName());
                if (r.FicheId is not { } finale)
                    return Results.Conflict(new
                    {
                        message = r.Refus ?? "Rattachement refusé.",
                        confirmable = r.Doublons.Bloquants.Count == 0 && r.Doublons.Probables.Count > 0,
                        partenaires = FichesEndpoints.Doublons(r.Doublons, user),
                    });
                if (finale != f.Id)
                {
                    // Le partenaire avait déjà sa fiche : le prospect y a été réuni. On reprend avec la fiche finale.
                    f = await db.Fiches.FirstAsync(x => x.Id == finale);
                    existante = await db.Ouvertures.FirstOrDefaultAsync(o => o.FicheId == f.Id && o.Entite == entite);
                    compteOuvert = await db.Conditions.AsNoTracking().AnyAsync(c => c.FicheId == f.Id && c.Entite == entite && c.CompteOuvertLe != null);
                    if (CircuitOuverture.ErreurDemande(existante, compteOuvert, societe) is { } erreurReunie) return FichesEndpoints.Conflit(erreurReunie);
                }
            }

            var maintenant = DateTime.UtcNow;
            var o = existante;
            if (o is null) { o = new OuvertureCompte { FicheId = f.Id, Entite = entite }; db.Ouvertures.Add(o); }
            CircuitOuverture.Demarrer(o, user.UserId(), user.UserName(), commentaire, maintenant);
            FichesEndpoints.Tracer(db, f.Id, user, Trace($"Demande d'ouverture de compte envoyée ({societe}).", commentaire));
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return FichesEndpoints.Conflit($"Une demande d'ouverture de compte est déjà en cours chez {societe}."); }
            await avis.AvertirDetenteursAsync(Droits.ComOuvertureValidation, GenresAvis.AValider, $"Ouverture de compte à valider : {f.RaisonSociale} ({societe})",
                "Une demande d'ouverture de compte attend la validation du manager commercial.", LienFiche(f.Id), entite, user.UserName());
            return Results.Ok(DetailOuverture(o, user));
        });

        // Étape en cours : valider (validation, revue), saisir le code client (dernière étape) ou refuser avec un motif.
        g.MapPost("/{id:guid}/traiter", async (Guid id, SaisieTraitement s, CommercialDbContext db, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var o = await db.Ouvertures.FirstOrDefaultAsync(x => x.Id == id);
            if (o is null || !user.VoitEntite(o.Entite)) return Results.NotFound();
            if (!CircuitOuverture.EnCours(o.Etape)) return FichesEndpoints.Conflit("Cette demande n'attend aucune étape.");
            if (!user.Peut(CircuitOuverture.Fonctionnalite(o.Etape)!)) return RefusEntite.Refuser("Cette étape ne relève pas de votre fonction.");
            var f = await db.Fiches.FirstAsync(x => x.Id == o.FicheId);
            var societe = RefusEntite.Libelle(o.Entite);
            var moi = user.UserId();
            var maintenant = DateTime.UtcNow;
            var commentaire = FichesEndpoints.Net(s.Commentaire);
            var etape = o.Etape;
            var titulaire = await db.Conditions.AsNoTracking().Where(c => c.FicheId == f.Id && c.Entite == o.Entite).Select(c => c.CommercialId).FirstOrDefaultAsync();
            IEnumerable<Guid> aInformer = titulaire is { } t ? [o.DemandeParId, t] : [o.DemandeParId];
            string lien = LienFiche(f.Id);

            if (s.Decision == "refuser")
            {
                if (CircuitOuverture.Refuser(o, moi, commentaire, maintenant) is { } erreurRefus) return FichesEndpoints.Conflit(erreurRefus);
                Nommer(o, user);
                FichesEndpoints.Tracer(db, f.Id, user, Trace($"Ouverture de compte refusée ({societe}).", commentaire));
                await db.SaveChangesAsync();
                await avis.AvertirAsync(aInformer, GenresAvis.Affecte, $"Ouverture de compte refusée : {f.RaisonSociale} ({societe})", commentaire!, lien, o.Entite, user.UserName());
                return Results.Ok(DetailOuverture(o, user));
            }
            if (s.Decision != "valider") return FichesEndpoints.Conflit("Choisissez de valider ou de refuser.");

            if (etape == EtapesOuverture.SaisieComptabilite)
            {
                if (CircuitOuverture.ErreurCode(s.Code) is { } erreurCode) return FichesEndpoints.Conflit(erreurCode);
                var code = CircuitOuverture.NormaliserCode(s.Code)!;
                // Code client unique par société : un autre client qui le porte déjà est nommé.
                var pris = await (from c in db.Conditions.AsNoTracking() join x in db.Fiches.AsNoTracking() on c.FicheId equals x.Id
                                  where c.Entite == o.Entite && c.CodeClient == code && c.FicheId != f.Id select x.RaisonSociale).FirstOrDefaultAsync();
                if (pris is not null) return FichesEndpoints.Conflit($"Le code {code} est déjà attribué à {pris} chez {societe}.");
                if (CircuitOuverture.Terminer(o, moi, s.Code, maintenant, out _) is { } erreurTerminer) return FichesEndpoints.Conflit(erreurTerminer);
                Nommer(o, user);

                var cond = await db.Conditions.FirstOrDefaultAsync(c => c.FicheId == f.Id && c.Entite == o.Entite);
                if (cond is null) { cond = new ConditionsSociete { FicheId = f.Id, Entite = o.Entite }; db.Conditions.Add(cond); }
                cond.CodeClient = code;
                cond.CompteOuvertLe = maintenant;
                cond.UpdatedAt = maintenant;
                // D3 : la fiche devient cliente à la fin de l'ouverture de compte.
                if (Rattachement.PasserClient(db, f, maintenant, $"ouverture de compte terminée chez {societe}")) f.StatutProspect = StatutsProspect.Qualifie;
                FichesEndpoints.Tracer(db, f.Id, user, Trace($"Compte client ouvert chez {societe}, code {code}.", commentaire));
                try { await db.SaveChangesAsync(); }
                catch (DbUpdateException) { return FichesEndpoints.Conflit($"Le code {code} est déjà attribué chez {societe}."); }
                await avis.AvertirAsync(aInformer, GenresAvis.Affecte, $"Compte ouvert : {f.RaisonSociale} ({societe}, code {code})", "Le compte client est ouvert.", lien, o.Entite, user.UserName());
                return Results.Ok(DetailOuverture(o, user));
            }

            if (CircuitOuverture.Valider(o, moi, maintenant) is { } erreurValidation) return FichesEndpoints.Conflit(erreurValidation);
            Nommer(o, user);
            FichesEndpoints.Tracer(db, f.Id, user, Trace(etape == EtapesOuverture.ValidationManager
                ? $"Ouverture de compte validée par le manager commercial ({societe})." : $"Ouverture de compte revue par la direction des ressources ({societe}).", commentaire));
            await db.SaveChangesAsync();
            await avis.AvertirDetenteursAsync(CircuitOuverture.Fonctionnalite(o.Etape)!, GenresAvis.AValider, $"Ouverture de compte à traiter : {f.RaisonSociale} ({societe})",
                CircuitOuverture.Libelle(o.Etape) + ".", lien, o.Entite, user.UserName());
            return Results.Ok(DetailOuverture(o, user));
        });
    }

    // ---------- Demandes de plafond

    private static void MapPlafonds(RouteGroupBuilder g)
    {
        g.MapGet("/", async (Guid? ficheId, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            if (ficheId is null) return Results.Ok(new { items = Array.Empty<object>() });
            if (!await perimetre.Fiches(user).AnyAsync(f => f.Id == ficheId)) return Results.NotFound();
            var lignes = (await db.DemandesPlafond.AsNoTracking().Where(d => d.FicheId == ficheId).OrderByDescending(d => d.CreatedAt).ToListAsync()).Where(d => user.VoitEntite(d.Entite));
            return Results.Ok(new { items = lignes.Select(d => DetailPlafond(d, user)) });
        });

        g.MapGet("/{id:guid}", async (Guid id, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var d = await db.DemandesPlafond.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (d is null || !user.VoitEntite(d.Entite)) return Results.NotFound();
            var voit = d.DemandeurId == user.UserId() || user.Peut(Droits.ComPlafondAvis) || user.Peut(Droits.ComPlafondDecision)
                || await perimetre.Fiches(user).AnyAsync(f => f.Id == d.FicheId);
            if (!voit) return Results.NotFound();
            var fiche = await db.Fiches.AsNoTracking().FirstAsync(f => f.Id == d.FicheId);
            return Results.Ok(new { demande = DetailPlafond(d, user), client = fiche.RaisonSociale, ficheId = fiche.Id });
        });

        g.MapPost("/", async (SaisiePlafond s, CommercialDbContext db, Perimetre perimetre, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var f = await perimetre.Fiches(user).FirstOrDefaultAsync(x => x.Id == s.FicheId);
            if (f is null) return Results.NotFound();
            if (!FichesEndpoints.PeutEcrire(user, f)) return RefusEntite.Refuser("Vous ne pouvez pas demander de plafond pour cette fiche.");
            if (f.Archive) return FichesEndpoints.Conflit("Cette fiche est archivée.");
            var entite = s.Entite ?? Perimetre.SocieteParDefaut(user);
            if (!Entites.Labels.ContainsKey(entite)) return FichesEndpoints.Conflit("Société inconnue.");
            if (user.RefusPiece(entite) is { } refusSociete) return refusSociete;
            if (await RefusPortefeuilleAsync(db, user, f.Id, entite) is { } refusPortefeuille) return refusPortefeuille;

            var erreurs = new Dictionary<string, string[]>();
            if (CircuitPlafond.ErreurMontant(s.MontantDemande) is { } erreurMontant) erreurs["montantDemande"] = [erreurMontant];
            var garantie = s.Garantie ?? Garanties.Aucune;
            if (!CircuitPlafond.ToutesGaranties.Contains(garantie)) erreurs["garantie"] = ["Garantie inconnue."];
            var modalite = FichesEndpoints.Net(s.ModaliteDemandee);
            var detail = FichesEndpoints.Net(s.GarantieDetail);
            var motif = FichesEndpoints.Net(s.Motif);
            if ((modalite?.Length ?? 0) > CircuitPlafond.LongueurMaxModalite) erreurs["modaliteDemandee"] = [$"La modalité compte {CircuitPlafond.LongueurMaxModalite} caractères au plus."];
            if ((detail?.Length ?? 0) > CircuitPlafond.LongueurMaxDetail) erreurs["garantieDetail"] = [$"Le détail de la garantie compte {CircuitPlafond.LongueurMaxDetail} caractères au plus."];
            if ((motif?.Length ?? 0) > CircuitPlafond.LongueurMaxMotif) erreurs["motif"] = [$"Le motif compte {CircuitPlafond.LongueurMaxMotif} caractères au plus."];
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);

            var societe = RefusEntite.Libelle(entite);
            var enCours = await db.DemandesPlafond.AnyAsync(d => d.FicheId == f.Id && d.Entite == entite
                && (d.Statut == StatutsPlafond.AttenteDirecteurCommercial || d.Statut == StatutsPlafond.AttenteDirection));
            if (CircuitPlafond.ErreurDemande(enCours, societe) is { } erreur) return FichesEndpoints.Conflit(erreur);

            var actuel = await db.Conditions.AsNoTracking().Where(c => c.FicheId == f.Id && c.Entite == entite).Select(c => c.PlafondCredit).FirstOrDefaultAsync();
            var d = new DemandePlafond
            {
                FicheId = f.Id, Entite = entite, DemandeurNom = user.UserName(), PlafondActuel = actuel, MontantDemande = s.MontantDemande!.Value,
                ModaliteDemandee = modalite, Garantie = garantie, GarantieDetail = garantie == Garanties.Aucune ? null : detail, Motif = motif,
            };
            var avisDOffice = user.Peut(Droits.ComPlafondAvis);
            CircuitPlafond.Demarrer(d, avisDOffice, user.UserId(), DateTime.UtcNow);
            Nommer(d, user);
            db.DemandesPlafond.Add(d);
            FichesEndpoints.Tracer(db, f.Id, user, $"Demande de plafond de crédit chez {societe} : {FormatFr.DH(d.MontantDemande)}.");
            await db.SaveChangesAsync();
            await avis.AvertirDetenteursAsync(avisDOffice ? Droits.ComPlafondDecision : Droits.ComPlafondAvis, GenresAvis.AValider,
                $"Plafond de crédit {(avisDOffice ? "à décider" : "à examiner")} : {f.RaisonSociale} ({societe}, {FormatFr.DH(d.MontantDemande)})",
                avisDOffice ? "Demande présentée par le directeur commercial." : "Une demande de plafond attend l'avis du directeur commercial.", LienFiche(f.Id), entite, user.UserName());
            return Results.Ok(DetailPlafond(d, user));
        });

        // Avis du directeur commercial : favorable ou défavorable (la demande part à la direction générale), ou refus direct.
        g.MapPost("/{id:guid}/avis", async (Guid id, SaisieAvis s, CommercialDbContext db, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var d = await db.DemandesPlafond.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null || !user.VoitEntite(d.Entite)) return Results.NotFound();
            if (!user.Peut(Droits.ComPlafondAvis)) return RefusEntite.Refuser("Seul le directeur commercial donne son avis sur une demande de plafond.");
            if (CircuitPlafond.DonnerAvis(d, user.UserId(), s.Decision, s.Avis, DateTime.UtcNow) is { } erreur) return FichesEndpoints.Conflit(erreur);
            Nommer(d, user);
            var f = await db.Fiches.AsNoTracking().FirstAsync(x => x.Id == d.FicheId);
            var societe = RefusEntite.Libelle(d.Entite);
            var libelle = s.Decision switch { DecisionsPlafond.Favorable => "favorable", DecisionsPlafond.Defavorable => "défavorable", _ => "refus" };
            FichesEndpoints.Tracer(db, f.Id, user, Trace($"Plafond de crédit chez {societe} : avis du directeur commercial {libelle}.", d.AvisDC));
            await db.SaveChangesAsync();
            if (d.Statut == StatutsPlafond.Refusee)
                await avis.AvertirAsync([d.DemandeurId], GenresAvis.Affecte, $"Plafond refusé : {f.RaisonSociale} ({societe})", d.AvisDC!, LienFiche(f.Id), d.Entite, user.UserName());
            else
                await avis.AvertirDetenteursAsync(Droits.ComPlafondDecision, GenresAvis.AValider, $"Plafond de crédit à décider : {f.RaisonSociale} ({societe}, {FormatFr.DH(d.MontantDemande)})",
                    $"Avis du directeur commercial : {libelle}.", LienFiche(f.Id), d.Entite, user.UserName());
            return Results.Ok(DetailPlafond(d, user));
        });

        // Décision de la direction générale : accordé, le montant devient le plafond de la société (rien ne se bloque, D5).
        g.MapPost("/{id:guid}/decision", async (Guid id, SaisieDecision s, CommercialDbContext db, ServiceAvis avis, ClaimsPrincipal user) =>
        {
            var d = await db.DemandesPlafond.FirstOrDefaultAsync(x => x.Id == id);
            if (d is null || !user.VoitEntite(d.Entite)) return Results.NotFound();
            if (!user.Peut(Droits.ComPlafondDecision)) return RefusEntite.Refuser("Seule la direction générale décide d'un plafond de crédit.");
            var maintenant = DateTime.UtcNow;
            if (CircuitPlafond.Decider(d, user.UserId(), s.Decision, s.MontantAccorde, s.ModaliteAccordee, s.Conditions, maintenant) is { } erreur) return FichesEndpoints.Conflit(erreur);
            Nommer(d, user);
            var f = await db.Fiches.AsNoTracking().FirstAsync(x => x.Id == d.FicheId);
            var societe = RefusEntite.Libelle(d.Entite);
            string titre, trace;
            if (d.Statut == StatutsPlafond.Accordee)
            {
                var cond = await db.Conditions.FirstOrDefaultAsync(c => c.FicheId == f.Id && c.Entite == d.Entite);
                if (cond is null) { cond = new ConditionsSociete { FicheId = f.Id, Entite = d.Entite }; db.Conditions.Add(cond); }
                cond.PlafondCredit = d.MontantAccorde;
                cond.PlafondModalite = d.ModaliteAccordee;
                cond.UpdatedAt = maintenant;
                trace = $"Plafond de crédit accordé chez {societe} : {FormatFr.DH(d.MontantAccorde!.Value)}.";
                titre = $"Plafond accordé : {f.RaisonSociale} ({societe}, {FormatFr.DH(d.MontantAccorde.Value)})";
            }
            else
            {
                trace = $"Plafond de crédit refusé par la direction générale chez {societe}.";
                titre = $"Plafond refusé : {f.RaisonSociale} ({societe})";
            }
            FichesEndpoints.Tracer(db, f.Id, user, Trace(trace, d.Conditions));
            await db.SaveChangesAsync();
            IEnumerable<Guid> destinataires = d.AvisDCParId is { } dc ? [d.DemandeurId, dc] : [d.DemandeurId];
            await avis.AvertirAsync(destinataires, GenresAvis.Affecte, titre, d.Conditions ?? "Décision de la direction générale.", LienFiche(f.Id), d.Entite, user.UserName());
            return Results.Ok(DetailPlafond(d, user));
        });
    }

    // ---------- Aides

    internal static string LienFiche(Guid ficheId) => $"/commercial/fiches/{ficheId}";

    /// <summary>Note de chronologie : la phrase, puis le commentaire sur une nouvelle ligne.</summary>
    private static string Trace(string phrase, string? commentaire) => string.IsNullOrWhiteSpace(commentaire) ? phrase : $"{phrase}\n{commentaire}";

    /// <summary>
    /// Mentions manquantes pour demander l'ouverture d'un compte : le registre de commerce et l'identifiant fiscal. Un prospect les porte
    /// lui-même ; après le rattachement, ils se lisent sur la fiche partenaire (champs dédiés de <see cref="PartenaireLegal"/>).
    /// </summary>
    internal static async Task<List<string>> IdentiteAsync(IPartenairesLookup partenaires, FicheCommerciale f)
    {
        bool rc, fiscal;
        if (f.PartenaireId is { } pid)
        {
            var legal = await partenaires.LegalAsync(pid);
            (rc, fiscal) = (!string.IsNullOrWhiteSpace(legal?.Rc), !string.IsNullOrWhiteSpace(legal?.IdentifiantFiscal));
        }
        else (rc, fiscal) = (!string.IsNullOrWhiteSpace(f.Rc), !string.IsNullOrWhiteSpace(f.IdentifiantFiscal));
        var manques = new List<string>();
        if (!rc) manques.Add("registre de commerce");
        if (!fiscal) manques.Add("identifiant fiscal");
        return manques;
    }

    /// <summary>Un technico-commercial ne demande que chez la société dont il est titulaire de la fiche (règle des conditions par société).</summary>
    private static async Task<IResult?> RefusPortefeuilleAsync(CommercialDbContext db, ClaimsPrincipal user, Guid ficheId, string entite)
    {
        if (!Perimetre.LimiteAuPortefeuille(user)) return null;
        var moi = user.UserId();
        return await db.Conditions.AsNoTracking().AnyAsync(c => c.FicheId == ficheId && c.Entite == entite && c.CommercialId == moi)
            ? null : RefusEntite.Refuser($"Vous n'êtes pas le commercial titulaire de ce client chez {RefusEntite.Libelle(entite)}.");
    }

    /// <summary>Nom de la personne qui vient de traiter une étape (validation, revue, saisie), recopié à côté de son identifiant.</summary>
    internal static void Nommer(OuvertureCompte o, ClaimsPrincipal u)
    {
        var (moi, nom) = (u.UserId(), u.UserName());
        if (o.ValidationParId == moi && o.ValidationParNom is null) o.ValidationParNom = nom;
        if (o.RevueParId == moi && o.RevueParNom is null) o.RevueParNom = nom;
        if (o.SaisieParId == moi && o.SaisieParNom is null) o.SaisieParNom = nom;
    }

    /// <summary>Nom de l'auteur de l'avis et de la décision d'un plafond, recopié à côté de son identifiant.</summary>
    internal static void Nommer(DemandePlafond d, ClaimsPrincipal u)
    {
        var (moi, nom) = (u.UserId(), u.UserName());
        if (d.AvisDCParId == moi && d.AvisDCParNom is null) d.AvisDCParNom = nom;
        if (d.DecisionParId == moi && d.DecisionParNom is null) d.DecisionParNom = nom;
    }

    internal static object DetailOuverture(OuvertureCompte o, ClaimsPrincipal user) => new
    {
        id = o.Id, ficheId = o.FicheId, entite = o.Entite, entiteLibelle = RefusEntite.Libelle(o.Entite), etape = o.Etape, etapeLibelle = CircuitOuverture.Libelle(o.Etape),
        demandeParId = o.DemandeParId, demandeParNom = o.DemandeParNom, demandeLe = o.DemandeLe, commentaire = o.Commentaire,
        validationParId = o.ValidationParId, validationParNom = o.ValidationParNom, validationLe = o.ValidationLe, revueParId = o.RevueParId, revueParNom = o.RevueParNom,
        revueLe = o.RevueLe, saisieParId = o.SaisieParId, saisieParNom = o.SaisieParNom, saisieLe = o.SaisieLe,
        droits = new { peutTraiter = CircuitOuverture.EnCours(o.Etape) && user.Peut(CircuitOuverture.Fonctionnalite(o.Etape)!) && user.VoitEntite(o.Entite) },
    };

    internal static object DetailPlafond(DemandePlafond d, ClaimsPrincipal user) => new
    {
        id = d.Id, ficheId = d.FicheId, entite = d.Entite, entiteLibelle = RefusEntite.Libelle(d.Entite), statut = d.Statut,
        demandeurId = d.DemandeurId, demandeurNom = d.DemandeurNom, demandeLe = d.CreatedAt, plafondActuel = d.PlafondActuel, montantDemande = d.MontantDemande,
        modaliteDemandee = d.ModaliteDemandee, garantie = d.Garantie, garantieLibelle = CircuitPlafond.LibelleGarantie(d.Garantie), garantieDetail = d.GarantieDetail, motif = d.Motif,
        avisDC = d.AvisDC, avisDCFavorable = d.AvisDCFavorable, avisDCParNom = d.AvisDCParNom, avisDCLe = d.AvisDCLe, montantAccorde = d.MontantAccorde, modaliteAccordee = d.ModaliteAccordee,
        conditions = d.Conditions, decisionParNom = d.DecisionParNom, decisionLe = d.DecisionLe,
        droits = new
        {
            peutDonnerAvis = d.Statut == StatutsPlafond.AttenteDirecteurCommercial && user.Peut(Droits.ComPlafondAvis),
            peutDecider = d.Statut == StatutsPlafond.AttenteDirection && user.Peut(Droits.ComPlafondDecision),
        },
    };
}
