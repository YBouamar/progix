using Microsoft.EntityFrameworkCore;
using Progix.Modules.Partenaires.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires;

public class PartenairesLookup(PartenairesDbContext db, IProjetsLookup projets) : IPartenairesLookup
{
    /// <summary>Téléphone, courriel et contacts (activité commerciale) : le module Commercial les masque lui-même selon les droits.</summary>
    public async Task<IReadOnlyDictionary<Guid, CoordonneesPartenaire>> CoordonneesAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var liste = ids.Distinct().ToList();
        if (liste.Count == 0) return new Dictionary<Guid, CoordonneesPartenaire>();
        var rows = await db.Partenaires.AsNoTracking().Include(p => p.Contacts).Where(p => liste.Contains(p.Id)).ToListAsync(ct);
        return rows.ToDictionary(p => p.Id, p => new CoordonneesPartenaire(p.Id, p.Telephone, p.Email,
            p.Contacts.OrderBy(c => c.CreatedAt).ThenBy(c => c.Nom).Select(c => new ContactPartenaire(c.Nom, c.Fonction, c.Telephone, c.Email)).ToList()));
    }

    /// <summary>
    /// Clients au sens de BUSINESS_RULES 14 : types client final et entreprise de construction, plus tout client d'un projet non supprimé ;
    /// non archivés ; fiche « société du groupe » exclue (décision D18). Le texte cherche dans le nom et la ville.
    /// </summary>
    public async Task<PageClients> ClientsAsync(string? texte, int page, int taille, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        taille = Math.Clamp(taille, 1, 100);
        var desProjets = (await projets.ClientsDesProjetsAsync(ct)).ToList();
        var types = Domain.TypesPartenaire.Clients.ToList();
        var query = db.Partenaires.AsNoTracking()
            .Where(p => !p.Archive && p.EntiteGroupe == null && (types.Contains(p.Type) || desProjets.Contains(p.Id)));
        if (!string.IsNullOrWhiteSpace(texte))
        {
            var like = $"%{texte.Trim()}%";
            query = query.Where(p => EF.Functions.ILike(p.RaisonSociale ?? "", like) || EF.Functions.ILike(p.Nom ?? "", like)
                || EF.Functions.ILike(p.Prenom ?? "", like) || EF.Functions.ILike(p.Ville ?? "", like));
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(p => p.RaisonSociale ?? p.Nom).ThenBy(p => p.Prenom).ThenBy(p => p.Id)
            .Skip((page - 1) * taille).Take(taille).ToListAsync(ct);
        return new PageClients(total, rows.Select(p => new ClientResume(p.Id, p.NomAffiche, p.Type, p.Ville, p.Ice)).ToList());
    }

    public async Task<IReadOnlyDictionary<Guid, string>> NomsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var liste = ids.Distinct().ToList();
        if (liste.Count == 0) return new Dictionary<Guid, string>();
        var rows = await db.Partenaires.AsNoTracking().Where(p => liste.Contains(p.Id)).ToListAsync(ct);
        return rows.ToDictionary(p => p.Id, p => p.NomAffiche);
    }

    public async Task<PartenaireFiche?> FicheGroupeAsync(string entite, CancellationToken ct = default)
    {
        var id = await db.Partenaires.AsNoTracking().Where(p => p.EntiteGroupe == entite).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
        return id is { } x ? (await FichesAsync([x], ct)).GetValueOrDefault(x) : null;
    }

    public async Task<IReadOnlyDictionary<Guid, PartenaireFiche>> FichesAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var liste = ids.Distinct().ToList();
        if (liste.Count == 0) return new Dictionary<Guid, PartenaireFiche>();
        var rows = await db.Partenaires.AsNoTracking().Include(p => p.Contacts).Where(p => liste.Contains(p.Id)).ToListAsync(ct);
        return rows.ToDictionary(p => p.Id, p =>
        {
            var c = p.Contacts.OrderBy(x => x.CreatedAt).FirstOrDefault();
            var contact = c is null ? p.Telephone : string.Join(" · ", new[] { c.Nom, c.Telephone ?? p.Telephone }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return new PartenaireFiche(p.Id, p.NomAffiche, p.Type, string.IsNullOrWhiteSpace(contact) ? null : contact, Exonere(p), p.EntiteGroupe);
        });
    }

    public async Task<IReadOnlyDictionary<Guid, PartenaireIdentite>> IdentitesAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var liste = ids.Distinct().ToList();
        if (liste.Count == 0) return new Dictionary<Guid, PartenaireIdentite>();
        var rows = await db.Partenaires.AsNoTracking().Where(p => liste.Contains(p.Id)).ToListAsync(ct);
        return rows.ToDictionary(p => p.Id, p => new PartenaireIdentite(p.Id, p.NomAffiche, p.Nature, p.Adresse, p.Ville, p.Telephone, p.Rc, p.Ice,
            p.Civilite, p.Nationalite, p.DateNaissance, p.LieuNaissance, p.Cin));
    }

    public async Task<PartenaireLegal?> LegalAsync(Guid id, CancellationToken ct = default)
    {
        var p = await db.Partenaires.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var manques = new List<string>();
        string? identifiants;
        if (p.Nature == Domain.Natures.Morale)
        {
            // Personne morale : ICE et registre de commerce exigés pour facturer et pour établir un contrat.
            // Identifiant fiscal (IF) et patente (ITP) ne bloquent ni la facture ni le contrat.
            if (string.IsNullOrWhiteSpace(p.Ice)) manques.Add("ICE");
            if (string.IsNullOrWhiteSpace(p.Rc)) manques.Add("registre de commerce");
            identifiants = string.Join(" · ", new[] { ("ICE", p.Ice), ("RC", p.Rc), ("IF", p.IdentifiantFiscal), ("Patente", p.Patente) }
                .Where(x => !string.IsNullOrWhiteSpace(x.Item2)).Select(x => $"{x.Item1} {x.Item2}"));
        }
        else identifiants = string.IsNullOrWhiteSpace(p.Cin) ? null : $"CIN {p.Cin}";
        var adresse = string.Join(", ", new[] { p.Adresse, p.Ville }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return new PartenaireLegal(p.Id, p.NomAffiche, p.Nature, string.IsNullOrWhiteSpace(identifiants) ? null : identifiants,
            adresse.Length == 0 ? null : adresse, Exonere(p), manques, p.Type,
            p.Nature == Domain.Natures.Morale && !string.IsNullOrWhiteSpace(p.Rc) ? p.Rc : null,
            p.Nature == Domain.Natures.Morale && !string.IsNullOrWhiteSpace(p.IdentifiantFiscal) ? p.IdentifiantFiscal : null);
    }

    /// <summary>Une attestation d'exonération expirée remet d'office le client à la TVA normale.</summary>
    private static bool Exonere(Domain.Partenaire p) =>
        p.ExonereTva && (p.AttestationExpiration is null || p.AttestationExpiration >= DateOnly.FromDateTime(DateTime.UtcNow));

    public async Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default)
    {
        var like = $"%{texte.Trim()}%";
        return await db.Partenaires.AsNoTracking()
            .Where(p => EF.Functions.ILike(p.RaisonSociale ?? "", like) || EF.Functions.ILike(p.Nom ?? "", like) || EF.Functions.ILike(p.Prenom ?? "", like))
            .Select(p => p.Id).Take(200).ToListAsync(ct);
    }
}
