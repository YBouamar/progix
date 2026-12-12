using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Partenaires.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Infrastructure;

/// <summary>
/// Fiche client de la société acheteuse du groupe (AFRICA PT chez BECOMAR) : créée d'office, ou adoptée si une fiche porte déjà son ICE,
/// puis tenue à jour depuis le Paramétrage. Elle ne s'archive pas.
/// </summary>
public class FichesGroupePartenaires(PartenairesDbContext db, ILogger<FichesGroupePartenaires> journal) : IFichesGroupe
{
    public async Task SynchroniserAsync(IdentiteSociete s, CancellationToken ct = default)
    {
        if (s.Code != CessionGroupe.Acheteur) return;
        var ice = Net(s.Ice);
        var p = await db.Partenaires.FirstOrDefaultAsync(x => x.EntiteGroupe == s.Code, ct)
            ?? (ice is null ? null : await db.Partenaires.FirstOrDefaultAsync(x => x.Ice == ice && x.EntiteGroupe == null, ct));
        if (p is null) { p = new Partenaire { Type = TypesPartenaire.ClientFinal }; db.Partenaires.Add(p); }
        else p.UpdatedAt = DateTime.UtcNow;
        // Un ICE déjà porté par une autre fiche n'est pas repris : le doublon se règle à la main.
        if (ice is not null && await db.Partenaires.AnyAsync(x => x.Ice == ice && x.Id != p.Id, ct))
        {
            journal.LogWarning("ICE de la société du groupe {Code} déjà porté par une autre fiche client : non repris.", s.Code);
            ice = p.Ice;
        }
        p.EntiteGroupe = s.Code; p.Nature = Natures.Morale; p.Archive = false;
        p.RaisonSociale = s.RaisonSociale.Trim(); p.Ice = ice; p.Rc = Net(s.Rc); p.IdentifiantFiscal = Net(s.IdentifiantFiscal); p.Patente = Net(s.Patente);
        p.Civilite = null; p.Nom = null; p.Prenom = null; p.Cin = null; p.Nationalite = null; p.DateNaissance = null; p.LieuNaissance = null;
        p.Adresse = Net(s.Adresse); p.Ville = Net(s.Ville); p.Telephone = Net(s.Telephone); p.Email = Net(s.Email);
        await db.SaveChangesAsync(ct);
    }

    private static string? Net(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
