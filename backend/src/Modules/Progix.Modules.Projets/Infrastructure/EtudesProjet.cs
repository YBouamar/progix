using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Ingénieur d'étude d'un projet et date de livraison de l'étude (2026-12-26) : le seul endroit qui les écrit. Les devis en brouillon et la demande du planning
/// encore ouverte suivent. Verrous pris dans le même ordre partout : la demande, puis le projet.
/// </summary>
public class EtudesProjet(ProjetsDbContext db, IUtilisateursLookup users, IEtudesDevis devis, SuiviEtudes suivi, ILogger<EtudesProjet> journal) : IIngenieurEtude
{
    public const string Depassee = "L'étude de ce projet vient d'être modifiée par une autre personne. Vérifiez la ligne, puis recommencez.";
    private const string DemandeEnCours = "La demande du planning dont vient ce projet est en cours : elle garde au moins un ingénieur. Choisissez un remplaçant.";

    public enum Resultat { Fait, Introuvable, Refuse }

    /// <summary>Affecte, remplace ou retire (<paramref name="userId"/> vide) l'ingénieur d'étude.</summary>
    /// <param name="version">Version lue par l'écran, ou null pour ne pas la contrôler.</param>
    public async Task<(Resultat Resultat, string? Refus)> AffecterAsync(Guid projetId, Guid? userId, int? version, string par, CancellationToken ct = default)
    {
        UtilisateurFiche? personne = null;
        var r = await AgirAsync(projetId, version, async (_, demande) =>
        {
            if (userId is Guid id)
            {
                var actuel = await ActuelAsync(projetId, ct);
                personne = actuel?.UserId == id ? new UtilisateurFiche(id, actuel.UserNom, "") : (await users.ParRolesAsync(EtudeProjet.RolesIngenieur, ct)).FirstOrDefault(u => u.Id == id);
                if (personne is null) return "Cette personne n'est pas un ingénieur actif.";
            }
            else if (demande is not null) return DemandeEnCours;
            var ancien = await DefinirAsync(projetId, personne, par, ct);
            if (demande is not null && personne is not null) SuivreIngenieur(demande, ancien, personne, par);
            return null;
        }, ct);
        if (r.Resultat == Resultat.Fait) await SuivreDevisAsync(projetId, personne, par, ct);
        return r;
    }

    /// <summary>Fixe ou retire la date de livraison ; elle retient l'étape où en est l'étude.</summary>
    public Task<(Resultat Resultat, string? Refus)> FixerDateAsync(Guid projetId, DateOnly? date, int? version, string par, CancellationToken ct = default) =>
        AgirAsync(projetId, version, async (p, demande) =>
        {
            await DaterAsync(p, date, par, ct);
            if (demande is not null && demande.DateLimite != date) { demande.FixerLimite(date); Avancer(demande); }
            return null;
        }, ct);

    private async Task<(Resultat Resultat, string? Refus)> AgirAsync(Guid projetId, int? version, Func<Projet, DemandePlanning?, Task<string?>> appliquer, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await db.DemandesPlanning.Where(x => x.ProjetId == projetId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct) is Guid demandeId) await db.VerrouillerDemandeAsync(demandeId, ct);
        await db.VerrouillerProjetAsync(projetId, ct);
        var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == projetId, ct);
        if (p is null) return (Resultat.Introuvable, null);
        if (p.Supprime) return (Resultat.Refuse, "Un projet supprimé est en lecture seule.");
        if (version is int v && v != p.EtudeVersion) return (Resultat.Refuse, Depassee);
        var demande = await db.DemandesPlanning.Include(x => x.Ingenieurs).FirstOrDefaultAsync(x => x.ProjetId == projetId && EtatsDemande.Ouvertes.Contains(x.Etat), ct);
        if (await appliquer(p, demande) is { } refus) return (Resultat.Refuse, refus);
        Avancer(p);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (Resultat.Fait, null);
    }

    private Task<Affectation?> ActuelAsync(Guid projetId, CancellationToken ct) =>
        db.Affectations.FirstOrDefaultAsync(a => a.ProjetId == projetId && a.Fonction == Fonctions.IngenieurEtude && a.Fin == null, ct);

    /// <summary>Clôt l'affectation en cours et ouvre la suivante, dans la transaction de l'appelant. Renvoie l'ingénieur remplacé ou retiré, ou null.</summary>
    private async Task<Guid?> DefinirAsync(Guid projetId, UtilisateurFiche? personne, string par, CancellationToken ct)
    {
        var actuel = await ActuelAsync(projetId, ct);
        if (actuel?.UserId == personne?.Id) return null;
        if (actuel is not null)
        {
            actuel.Fin = HeureMaroc.Aujourdhui; actuel.RetirePar = par; actuel.UpdatedAt = DateTime.UtcNow;
            // Écrite d'abord : la base n'admet qu'un ingénieur d'étude actif par projet.
            await db.SaveChangesAsync(ct);
        }
        if (personne is not null)
            db.Affectations.Add(new Affectation { ProjetId = projetId, Fonction = Fonctions.IngenieurEtude, UserId = personne.Id, UserNom = personne.Nom, AffectePar = par, Debut = HeureMaroc.Aujourdhui });
        return actuel?.UserId;
    }

    private async Task DaterAsync(Projet p, DateOnly? date, string par, CancellationToken ct)
    {
        p.DateEtude = date;
        p.DateEtudeFixeeLe = date is null ? null : DateTime.UtcNow;
        p.DateEtudeFixeePar = date is null ? null : par;
        p.DateEtudePhase = date is null ? null : DateEtude.Phase((await suivi.UnAsync(p.Id, ct))?.Etapes ?? []);
    }

    /// <summary>Le nouvel ingénieur prend la première place de la demande, celle de l'ancien ; les autres ingénieurs y restent.</summary>
    private void SuivreIngenieur(DemandePlanning d, Guid? ancien, UtilisateurFiche personne, string par)
    {
        if (d.Ingenieurs.FirstOrDefault(i => i.Ordre == d.Ingenieurs.Min(x => x.Ordre))?.UserId == personne.Id) return;
        if (d.Ingenieurs.FirstOrDefault(i => i.UserId == ancien) is { } sortant) { db.IngenieursDemandes.Remove(sortant); d.Ingenieurs.Remove(sortant); }
        if (d.Ingenieurs.FirstOrDefault(i => i.UserId == personne.Id) is not { } entrant)
            db.IngenieursDemandes.Add(entrant = new IngenieurDemande { DemandeId = d.Id, UserId = personne.Id, UserNom = personne.Nom, AffectePar = par });
        var ordre = 0;
        entrant.Ordre = 0;
        foreach (var i in d.Ingenieurs.Where(i => i != entrant).OrderBy(i => i.Ordre)) i.Ordre = ++ordre;
        Avancer(d);
    }

    private static void Avancer(Projet p) { p.EtudeVersion++; p.UpdatedAt = DateTime.UtcNow; }
    private static void Avancer(DemandePlanning d) { d.Version++; d.UpdatedAt = DateTime.UtcNow; }

    /// <summary>Le premier ingénieur encore actif d'une demande : c'est lui l'ingénieur d'étude de son projet.</summary>
    public async Task<UtilisateurFiche?> PremierActifAsync(DemandePlanning d, CancellationToken ct = default)
    {
        if (d.Ingenieurs.Count == 0) return null;
        var actifs = await users.ParRolesAsync(EtudeProjet.RolesIngenieur, ct);
        return d.Ingenieurs.OrderBy(i => i.Ordre).Select(i => actifs.FirstOrDefault(u => u.Id == i.UserId)).FirstOrDefault(u => u is not null);
    }

    /// <summary>
    /// Demande liée modifiée dans le planning : son projet suit, dans la transaction de l'appelant qui a verrouillé la demande. Seul ce qui a changé passe d'un côté à l'autre.
    /// Renvoie l'ingénieur à reprendre sur les devis une fois la transaction validée, ou null.
    /// </summary>
    public async Task<UtilisateurFiche?> SuivreDemandeAsync(DemandePlanning d, UtilisateurFiche? premierAvant, DateOnly? dateAvant, string par, CancellationToken ct = default)
    {
        if (d.ProjetId is not Guid projetId || !EtatsDemande.Ouvertes.Contains(d.Etat)) return null;
        var premier = await PremierActifAsync(d, ct);
        var (ingenieurChange, dateChange) = (premier is not null && premier.Id != premierAvant?.Id, d.DateLimite != dateAvant);
        if (!ingenieurChange && !dateChange) return null;
        await db.VerrouillerProjetAsync(projetId, ct);
        var p = await db.Projets.FirstAsync(x => x.Id == projetId, ct);
        if (p.Supprime) return null;
        if (ingenieurChange) await DefinirAsync(projetId, premier, par, ct);
        if (dateChange) await DaterAsync(p, d.DateLimite, par, ct);
        Avancer(p);
        return ingenieurChange ? premier : null;
    }

    /// <summary>Demande devenue un projet, dans la même transaction : son premier ingénieur actif et, tant qu'elle n'est pas envoyée, sa date limite.</summary>
    public async Task ReprendreDemandeAsync(DemandePlanning d, Projet p, string par, CancellationToken ct = default)
    {
        if (await PremierActifAsync(d, ct) is { } premier) await DefinirAsync(p.Id, premier, par, ct);
        // Une date limite déjà tenue ne met pas l'étude en retard.
        if (d.DateLimite is { } limite && EtatsDemande.Ouvertes.Contains(d.Etat)) await DaterAsync(p, limite, par, ct);
    }

    /// <summary>
    /// Projet créé par un ingénieur (2026-12-31) : il en devient aussitôt l'ingénieur d'étude, dans la transaction de l'appelant. L'ingénieur en chef et la direction,
    /// qui créent pour les autres, affectent eux-mêmes ; une demande du planning garde d'abord son propre ingénieur.
    /// </summary>
    public async Task AffecterCreateurAsync(Projet p, ClaimsPrincipal user, CancellationToken ct = default)
    {
        if (!PerimetreIngenieur.Restreint(user) || await ActuelAsync(p.Id, ct) is not null) return;
        await DefinirAsync(p.Id, new UtilisateurFiche(user.UserId(), user.UserName(), ""), user.UserName(), ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Un échec ici ne défait pas l'affectation : les brouillons reprennent aussi l'ingénieur du projet à leur enregistrement et à leur envoi.</summary>
    public async Task SuivreDevisAsync(Guid projetId, UtilisateurFiche? personne, string par, CancellationToken ct = default)
    {
        try { await devis.SuivreIngenieurAsync(projetId, personne?.Id, personne?.Nom, par, ct); }
        catch (Exception ex) { journal.LogWarning(ex, "Devis en brouillon du projet {Projet} non mis à jour avec l'ingénieur d'étude", projetId); }
    }

    public async Task<PersonneEtude?> ActuelAsync(Guid projetId, bool premierDevis, Guid createurId, string createur, CancellationToken ct = default)
    {
        if (await ActuelAsync(projetId, ct) is { } a) return new PersonneEtude(a.UserId, a.UserNom);
        if (!premierDevis) return null;
        var actifs = await users.ParRolesAsync(EtudeProjet.RolesIngenieur, ct);
        var demande = await db.DemandesPlanning.AsNoTracking().Include(d => d.Ingenieurs).FirstOrDefaultAsync(d => d.ProjetId == projetId, ct);
        if ((actifs.FirstOrDefault(u => u.Id == createurId) ?? (demande is null ? null : await PremierActifAsync(demande, ct))) is not { } personne) return null;
        await AffecterAsync(projetId, personne.Id, null, createur, ct);
        return await ActuelAsync(projetId, ct) is { } nouveau ? new PersonneEtude(nouveau.UserId, nouveau.UserNom) : null;
    }
}
