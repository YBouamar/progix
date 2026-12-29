namespace Progix.Modules.Partenaires.Application;

public record ContactDto(Guid? Id, string Nom, string? Fonction, string? Telephone, string? Email);

public record PartenaireListItem(Guid Id, string Type, string TypeLabel, string Nature, string Nom,
    string? Identifiant, string? Ville, string? Telephone, string? Email, bool ExonereTva, bool Archive, int NbContacts, bool AVerifier = false,
    bool Supprime = false, string? SuppressionMotif = null, string? SuppressionPar = null, DateTime? SuppressionLe = null);

public record PartenaireDetail(Guid Id, string Type, string Nature, string Nom,
    string? RaisonSociale, string? Ice, string? Rc, string? IdentifiantFiscal, string? Patente,
    string? Civilite, string? NomFamille, string? Prenom, string? Cin, string? Nationalite,
    DateOnly? DateNaissance, string? LieuNaissance,
    string? Adresse, string? Ville, string? Telephone, string? Email,
    bool ExonereTva, bool Archive, DateTime CreatedAt, DateTime? UpdatedAt, List<ContactDto> Contacts,
    string? AttestationNumero = null, DateOnly? AttestationExpiration = null,
    string? Provenance = null, bool AVerifier = false, DateTime? VerifieLe = null, string? VerifiePar = null, string? Version = null, bool Supprime = false);

public record SuppressionInput(string? Motif);

/// <param name="Version">Version de la fiche affichée ; fournie, elle évite d'écraser ce qui a été enregistré ou reçu entre-temps.</param>
public record PartenaireInput(string Type, string Nature,
    string? RaisonSociale, string? Ice, string? Rc, string? IdentifiantFiscal, string? Patente,
    string? Civilite, string? NomFamille, string? Prenom, string? Cin, string? Nationalite,
    DateOnly? DateNaissance, string? LieuNaissance,
    string? Adresse, string? Ville, string? Telephone, string? Email,
    bool ExonereTva, List<ContactDto>? Contacts, string? AttestationNumero = null, DateOnly? AttestationExpiration = null, string? Version = null);

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
