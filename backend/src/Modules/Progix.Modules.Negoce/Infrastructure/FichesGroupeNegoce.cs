using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Negoce.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Infrastructure;

/// <summary>
/// Fiche fournisseur de la société vendeuse du groupe (BECOMAR chez AFRICA PT) : créée d'office, ou adoptée si un fournisseur porte déjà
/// son ICE ou son nom, puis tenue à jour depuis le Paramétrage. Elle reste active.
/// </summary>
public class FichesGroupeNegoce(NegoceDbContext db, ILogger<FichesGroupeNegoce> journal) : IFichesGroupe
{
    public async Task SynchroniserAsync(IdentiteSociete s, CancellationToken ct = default)
    {
        if (s.Code != CessionGroupe.Vendeur) return;
        var ice = Net(s.Ice);
        var nom = s.RaisonSociale.Trim();
        var f = await db.Fournisseurs.FirstOrDefaultAsync(x => x.EntiteGroupe == s.Code, ct)
            ?? (ice is null ? null : await db.Fournisseurs.FirstOrDefaultAsync(x => x.Ice == ice && x.EntiteGroupe == null, ct))
            ?? await db.Fournisseurs.FirstOrDefaultAsync(x => x.Nom == nom && x.EntiteGroupe == null, ct);
        if (f is null) { f = new Fournisseur(); db.Fournisseurs.Add(f); }
        else f.UpdatedAt = DateTime.UtcNow;
        // Le nom d'un fournisseur est unique : s'il est déjà pris par une autre fiche, l'ancien nom est gardé.
        if (await db.Fournisseurs.AnyAsync(x => x.Nom == nom && x.Id != f.Id, ct))
        {
            journal.LogWarning("Nom de la société du groupe {Code} déjà porté par un autre fournisseur : non repris.", s.Code);
            if (f.Nom.Length == 0) nom = $"{nom} ({s.Code})"; else nom = f.Nom;
        }
        f.EntiteGroupe = s.Code; f.Actif = true; f.Nom = nom; f.Ice = ice;
        f.Adresse = Net(s.Adresse); f.Ville = Net(s.Ville); f.Telephone = Net(s.Telephone); f.Email = Net(s.Email);
        await db.SaveChangesAsync(ct);
    }

    private static string? Net(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
