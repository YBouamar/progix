using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Domain;

/// <summary>Unité de vente ou de stock d'un article : pièce, mètre, mètre carré, tonne...</summary>
public class Unite : Entity
{
    public string Libelle { get; set; } = "";
    public string Symbole { get; set; } = "";
    public bool Actif { get; set; } = true;
}

public class CategorieArticle : Entity
{
    public string Libelle { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Un article est acheté à des fournisseurs, ou produit à l'usine (pas de prix d'achat : un coût moyen saisi).</summary>
public static class OriginesArticle
{
    public const string Achete = "achete";
    public const string Produit = "produit";

    public static bool Valide(string? o) => o is Achete or Produit;
}

public class Article : Entity
{
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public Guid CategorieId { get; set; }
    public CategorieArticle? Categorie { get; set; }
    public Guid UniteId { get; set; }
    public Unite? Unite { get; set; }

    public string Origine { get; set; } = OriginesArticle.Achete;

    /// <summary>Poids d'un mètre, en kilogrammes, pour un article stocké en tonnes et mesuré en mètres (toron T15,7 : 1,18).</summary>
    public decimal? KgParMetre { get; set; }

    /// <summary>
    /// Article de la post-tension consommé par les commandes usine : « toron », « gaine:4 », « ancrage:4 » ou « accessoire:identifiant ».
    /// Vide pour les autres articles.
    /// </summary>
    public string? CodeLogistique { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Prix d'achat hors taxe d'un article chez un fournisseur. Un seul prix par couple article et fournisseur.</summary>
public class PrixFournisseur : Entity
{
    public Guid ArticleId { get; set; }
    public Guid FournisseurId { get; set; }
    public decimal PrixAchat { get; set; }
}

public class Fournisseur : Entity
{
    public string Nom { get; set; } = "";
    public string? Contact { get; set; }
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    public string? Adresse { get; set; }
    public string? Ville { get; set; }
    public string? Ice { get; set; }
    public string? Notes { get; set; }
    public bool Actif { get; set; } = true;

    /// <summary>Code de l'entité du groupe que représente cette fiche (cession entre sociétés) : son identité suit le Paramétrage.</summary>
    public string? EntiteGroupe { get; set; }
}

/// <summary>TVA des ventes directes et des achats : 20 % partout, sauf client exonéré.</summary>
public static class Tva
{
    public const decimal Taux = 20m;
}

public static class Montants
{
    public static decimal Arrondir(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static decimal LigneHT(decimal quantite, decimal prix) => Arrondir(quantite * prix);

    public static decimal TvaDe(decimal ht, decimal taux) => Arrondir(ht * taux / 100m);
}
