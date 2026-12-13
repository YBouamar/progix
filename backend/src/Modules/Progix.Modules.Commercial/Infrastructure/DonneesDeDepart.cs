using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>
/// Valeurs de départ, reprises d'Accroch' : listes, services des réclamations (décision D17) et paramètres. Chaque liste est posée une seule fois,
/// quand elle est vide : elle se règle ensuite dans les paramètres commerciaux.
/// </summary>
public static class DonneesDeDepart
{
    public static readonly IReadOnlyDictionary<string, (string Code, string Libelle, string? Activite)[]> Listes = new Dictionary<string, (string, string, string?)[]>
    {
        [TypesListe.Source] =
        [
            ("salon", "Salon", null), ("terrain", "Prospection terrain", null), ("prescripteur", "Prescripteur", null), ("appel_entrant", "Appel entrant", null),
            ("site_web", "Site web", null), ("recommandation", "Recommandation", null), ("appel_offres", "Appel d'offres", null), ("autre", "Autre", null),
        ],
        [TypesListe.Segment] =
        [
            ("negociant", "Négociant", null), ("btp", "BTP", null), ("bpe", "BPE", null), ("prefabricant", "Préfabricant", null),
            ("promoteur", "Promoteur", null), ("particulier", "Particulier", null), ("autres", "Autres", null),
        ],
        [TypesListe.Produit] =
        [
            ("dab", "DAB", null), ("reticule_cassettones", "Réticulé cassettones", null), ("reticule_blocs_polystyrene", "Réticulé blocs polystyrène", null),
            ("delta", "Delta", null), ("pp", "Poutres PP", null), ("poteaux", "Poteaux", null), ("poutrelles", "Poutrelles", null), ("hourdis", "Hourdis", null),
            ("pts", "PTS", null), ("post_tension", "Post-tension", "post_tension"), ("blocs_eps", "Blocs EPS", null), ("agglos", "Agglos", null),
            ("bordures", "Bordures", null), ("paves", "Pavés", null), ("autre", "Autre", null),
        ],
        [TypesListe.MotifPerte] =
        [
            ("prix", "Prix", null), ("qualite_produits", "Qualité des produits", null), ("qualite_service", "Qualité de service", null),
            ("modalite_paiement", "Modalités de paiement", null), ("delai_livraison", "Délai de livraison", null),
            ("relation_prescripteur", "Relation avec le prescripteur", null), ("autre", "Autre", null),
        ],
        [TypesListe.NatureService] =
        [
            ("retard_livraison", "Retard de livraison", null), ("nc_quantite", "Non-conformité de quantité", null),
            ("retard_plans_pose", "Retard de transmission des plans de pose", null), ("qualite_factures", "Qualité des factures", null),
            ("non_remplacement_casse", "Non-remplacement de casse", null), ("non_recuperation_produits", "Non-récupération des produits sur chantier", null),
            ("relation_commercial", "Relation avec le commercial", null), ("retard_reponse_reclamation", "Retard de réponse à la réclamation", null),
            ("autre", "Autre", null),
        ],
    };

    /// <summary>Services des réclamations et fonctions de PROGIX qui en fournissent le responsable (décision D17).</summary>
    public static readonly (string Code, string Libelle, string[] Fonctions)[] Services =
    [
        ("logistique", "Logistique", [Roles.ResponsableLogistique, Roles.GestionnaireStock, Roles.Magasinier]),
        ("production", "Production", [Roles.ResponsableProduction]),
        ("commercial", "Commercial", [Roles.DirecteurCommercial, Roles.ManagerCommercial, Roles.TechnicoCommercial]),
        ("facturation", "Facturation", [Roles.ComptabiliteClient, Roles.ResponsableAdministratif]),
        ("bureau_etudes", "Bureau d'études", [Roles.IngenieurChef, Roles.Ingenieur]),
        ("qualite", "Qualité", [Roles.ResponsableQualite]),
    ];

    public static readonly IReadOnlyDictionary<string, string> Parametres = new Dictionary<string, string>
    {
        [ClesParametre.HeuresH24] = "24", [ClesParametre.HeuresH48] = "48", [ClesParametre.HeuresPlus48h] = "120",
        [ClesParametre.JoursVerification] = "7", [ClesParametre.JoursActions] = "7", [ClesParametre.MoisAvis] = "6",
    };

    public static async Task InstallerAsync(CommercialDbContext db, CancellationToken ct)
    {
        var typesPresents = await db.Listes.Select(l => l.Type).Distinct().ToListAsync(ct);
        foreach (var (type, valeurs) in Listes.Where(l => !typesPresents.Contains(l.Key)))
            db.Listes.AddRange(valeurs.Select((v, i) => new ValeurListe { Type = type, Code = v.Code, Libelle = v.Libelle, Activite = v.Activite, Ordre = i + 1 }));
        if (!await db.Services.AnyAsync(ct))
            db.Services.AddRange(Services.Select((s, i) => new ServiceReclamation { Code = s.Code, Libelle = s.Libelle, Fonctions = [.. s.Fonctions], Ordre = i + 1 }));
        var cles = await db.Parametres.Select(p => p.Cle).ToListAsync(ct);
        foreach (var (cle, valeur) in Parametres.Where(p => !cles.Contains(p.Key)))
            db.Parametres.Add(new ParametreCommercial { Cle = cle, Valeur = valeur });
        await db.SaveChangesAsync(ct);
    }
}
