using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Domain;

public static class TypesPartenaire
{
    public const string ClientFinal = "client_final";
    public const string Bet = "bet";
    public const string Bct = "bct";
    public const string Architecte = "architecte";
    public const string Laboratoire = "laboratoire";
    public const string EntrepriseConstruction = "entreprise_construction";
    /// <summary>Partenaire qui intervient sur les services (lot 5) : BBR, Aquila...</summary>
    public const string SousTraitant = "sous_traitant";
    /// <summary>
    /// Partenaire qui n'est que maître d'ouvrage (décision D12). Type non exclusif : le maître d'ouvrage d'un projet ou d'une affaire se choisit
    /// parmi tous les partenaires, quel que soit leur type. N'en fait pas un client (BUSINESS_RULES 14), sauf s'il est client d'un projet.
    /// </summary>
    public const string MaitreOuvrage = "maitre_ouvrage";

    /// <summary>Libellés des types, partagés avec les autres modules (<see cref="LibellesTypesPartenaire"/>).</summary>
    public static IReadOnlyDictionary<string, string> Labels => LibellesTypesPartenaire.Labels;

    /// <summary>Types qui font d'un partenaire un client (BUSINESS_RULES 14) ; tout client d'un projet en est un aussi.</summary>
    public static readonly IReadOnlyList<string> Clients = [ClientFinal, EntrepriseConstruction];
}

public static class Natures
{
    public const string Morale = "morale";
    public const string Physique = "physique";
    /// <summary>Catégorie libre : un nom suffit, aucun identifiant légal (ICE, RC, IF, patente, CIN).</summary>
    public const string Autre = "autre";
}

public static class Provenances
{
    public const string ImportWord = "import_word";
    public const string Lien = "lien";
}

/// <summary>Client ou partenaire : personne morale ou personne physique.</summary>
public class Partenaire : Entity
{
    public string Type { get; set; } = TypesPartenaire.ClientFinal;
    public string Nature { get; set; } = Natures.Morale;

    // Personne morale
    public string? RaisonSociale { get; set; }
    public string? Ice { get; set; }
    public string? Rc { get; set; }
    public string? IdentifiantFiscal { get; set; }
    public string? Patente { get; set; }

    // Personne physique
    public string? Civilite { get; set; }
    public string? Nom { get; set; }
    public string? Prenom { get; set; }
    public string? Cin { get; set; }
    public string? Nationalite { get; set; }
    public DateOnly? DateNaissance { get; set; }
    public string? LieuNaissance { get; set; }

    // Coordonnées
    public string? Adresse { get; set; }
    public string? Ville { get; set; }
    public string? Telephone { get; set; }
    public string? Email { get; set; }

    /// <summary>Client exonéré de TVA : TVA à 0 % sur ses documents, la ligne reste affichée.</summary>
    public bool ExonereTva { get; set; }
    /// <summary>Attestation d'exonération de la DGI : gardée sur la fiche, jamais imprimée sur les documents.</summary>
    public string? AttestationNumero { get; set; }
    public DateOnly? AttestationExpiration { get; set; }

    public bool Archive { get; set; }

    /// <summary>Code de l'entité du groupe que représente cette fiche (cession entre sociétés) : son identité suit le Paramétrage.</summary>
    public string? EntiteGroupe { get; set; }
    /// <summary>D'où vient la fiche : voir <see cref="Provenances"/> ; null pour une saisie ou une reprise ordinaire.</summary>
    public string? Provenance { get; set; }
    /// <summary>Fiche remplie par le client lui-même, qu'une personne de l'entreprise doit encore contrôler.</summary>
    public bool AVerifier { get; set; }
    public DateTime? VerifieLe { get; set; }
    public string? VerifiePar { get; set; }

    public List<Contact> Contacts { get; set; } = [];

    public string NomAffiche => Nature != Natures.Physique
        ? RaisonSociale ?? ""
        : string.Join(' ', new[] { Civilite, Prenom, Nom }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

public class Contact : Entity
{
    public Guid PartenaireId { get; set; }
    public string Nom { get; set; } = "";
    public string? Fonction { get; set; }
    public string? Telephone { get; set; }
    public string? Email { get; set; }
}
