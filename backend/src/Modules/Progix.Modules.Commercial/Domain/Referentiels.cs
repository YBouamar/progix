using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Domain;

/// <summary>Région commerciale (portefeuille, prévisions de CA), distincte des régions de chantier (décision D10).</summary>
public class RegionCommerciale : Entity
{
    public string Nom { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Membre de l'équipe commerciale : région, initiales, présence dans les statistiques (réglés par le directeur commercial, décision D20).</summary>
public class MembreEquipe : Entity
{
    public Guid UserId { get; set; }
    public string Nom { get; set; } = "";
    public Guid? RegionId { get; set; }
    public string? Initiales { get; set; }
    public bool DansStatistiques { get; set; } = true;
}

/// <summary>Valeur d'une liste paramétrable (source, segment, produit d'intérêt, motif de perte, nature de service d'une réclamation).</summary>
public class ValeurListe : Entity
{
    public string Type { get; set; } = "";
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
    /// <summary>Produit d'intérêt : activité de PROGIX correspondante (statistiques), facultative.</summary>
    public string? Activite { get; set; }
    /// <summary>Produit d'intérêt : catégorie d'articles du négoce correspondante, facultative.</summary>
    public Guid? CategorieArticleId { get; set; }
}

/// <summary>
/// Service chargé du traitement d'une réclamation, rattaché à des fonctions de PROGIX (décision D17) : le responsable désigné se choisit
/// parmi les personnes de ces fonctions et accède à ses réclamations sans autre droit.
/// </summary>
public class ServiceReclamation : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
    public List<string> Fonctions { get; set; } = [];
}

public class Concurrent : Entity
{
    public string Nom { get; set; } = "";
    public string? Ville { get; set; }
}

/// <summary>Paramètre du module (délais des réclamations, alertes...), sous forme clé et valeur.</summary>
public class ParametreCommercial
{
    public string Cle { get; set; } = "";
    public string Valeur { get; set; } = "";
}

/// <summary>Compteur de numérotation par type, société et année.</summary>
public class CompteurCommercial
{
    public string Cle { get; set; } = "";
    public int Valeur { get; set; }
}
