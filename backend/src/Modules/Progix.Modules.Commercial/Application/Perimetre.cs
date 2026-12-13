using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Qui voit quoi dans le module (service transverse, gelé après le lot 0). Règles reprises d'Accroch' et de la revue du 2026-12-13 :
/// <list type="bullet">
/// <item>une fonction « seulement ses affectations » (technico-commercial) ne voit que son portefeuille, ses affaires et ses chiffres ;</item>
/// <item>sans droit sur les affaires, on ne voit que celles dont on est le technicien d'étude, quel que soit le périmètre de la fonction ;</item>
/// <item>réclamations : le technico-commercial voit celles de ses clients ou qu'il a enregistrées ; une personne sans droit sur les réclamations,
/// celles dont elle est responsable ou qu'elle a enregistrées (le responsable désigné y accède sans autre droit, décision D17) ;</item>
/// <item>un compte limité à une société ne voit que les affaires, réclamations et demandes de cette société.</item>
/// </list>
/// </summary>
public class Perimetre(CommercialDbContext db)
{
    /// <summary>Vrai si la personne a au moins la consultation d'une fonctionnalité de l'activité commerciale.</summary>
    public static bool AUnDroitCommercial(ClaimsPrincipal u) => Droits.CodesCommerciaux.Any(c => u.Peut(c));

    /// <summary>Société d'une nouvelle affaire ou réclamation : la société imposée du compte, sinon BECOMAR (Accroch' servait BECOMAR).</summary>
    public static string SocieteParDefaut(ClaimsPrincipal u) => u.EntiteImposee() ?? Entites.Bbr;

    /// <summary>Vrai si la personne est limitée à son portefeuille (technico-commercial).</summary>
    public static bool LimiteAuPortefeuille(ClaimsPrincipal u) => u.SeulementAffectations();

    /// <summary>Identifiants des fiches du portefeuille de la personne (titulaire chez une société).</summary>
    public IQueryable<Guid> FichesDuPortefeuille(Guid userId) =>
        db.Conditions.Where(c => c.CommercialId == userId).Select(c => c.FicheId);

    /// <summary>Fiches visibles : toutes avec un droit sur les fiches ou les prospects, son portefeuille pour un technico-commercial.</summary>
    public IQueryable<FicheCommerciale> Fiches(ClaimsPrincipal u)
    {
        if (!u.Peut(Droits.ComTiers) && !u.Peut(Droits.ComProspects)) return db.Fiches.Where(_ => false);
        if (!LimiteAuPortefeuille(u)) return db.Fiches;
        var moi = u.UserId();
        var portefeuille = FichesDuPortefeuille(moi);
        return db.Fiches.Where(f => portefeuille.Contains(f.Id));
    }

    /// <summary>Affaires du carnet : toutes (société filtrée) avec le droit carnet hors portefeuille (logistique), sinon le périmètre des affaires.</summary>
    public IQueryable<Affaire> AffairesDuCarnet(ClaimsPrincipal u)
    {
        if (!u.Peut(Droits.ComCarnet) || LimiteAuPortefeuille(u)) return Affaires(u);
        var q = db.Affaires.AsQueryable();
        return u.EntiteImposee() is { } e ? q.Where(a => a.Entite == e) : q;
    }

    /// <summary>Vrai si la personne voit ce client chez cette société (balance, impayés, règlements) : société imposée respectée, technico-commercial titulaire du client.</summary>
    public static bool VoitClient(ClaimsPrincipal u, string entite, ConditionsBalance? conditions) =>
        u.VoitEntite(entite) && (!LimiteAuPortefeuille(u) || conditions?.CommercialId == u.UserId());

    /// <summary>Noms de l'équipe commerciale (paramètres) : ils priment sur le nom porté par la pièce.</summary>
    public static async Task<IReadOnlyDictionary<Guid, string>> NomsEquipeAsync(CommercialDbContext db, CancellationToken ct = default) =>
        await db.Equipe.AsNoTracking().ToDictionaryAsync(m => m.UserId, m => m.Nom, ct);

    /// <summary>Affaires visibles, filtrées par la société imposée.</summary>
    public IQueryable<Affaire> Affaires(ClaimsPrincipal u)
    {
        var moi = u.UserId();
        var q = db.Affaires.AsQueryable();
        if (u.EntiteImposee() is { } e) q = q.Where(a => a.Entite == e);
        if (!u.Peut(Droits.ComAffaires)) return q.Where(a => a.TechnicienId == moi);
        return LimiteAuPortefeuille(u) ? q.Where(a => a.CommercialId == moi || a.TechnicienId == moi) : q;
    }

    /// <summary>Réclamations visibles, filtrées par la société imposée.</summary>
    public IQueryable<Reclamation> Reclamations(ClaimsPrincipal u)
    {
        var moi = u.UserId();
        var q = db.Reclamations.AsQueryable();
        if (u.EntiteImposee() is { } e) q = q.Where(r => r.Entite == e);
        if (!u.Peut(Droits.ComReclamations)) return q.Where(r => r.ResponsableId == moi || r.EnregistreeParId == moi);
        if (!LimiteAuPortefeuille(u)) return q;
        var portefeuille = FichesDuPortefeuille(moi);
        return q.Where(r => portefeuille.Contains(r.FicheId) || r.EnregistreeParId == moi);
    }

    /// <summary>Vrai si la personne lit les téléphones et courriels (sinon ils sont masqués côté serveur, voir <see cref="Masquage"/>).</summary>
    public static bool VoitCoordonnees(ClaimsPrincipal u) => u.Peut(Droits.ComCoordonnees);
}
