using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Endpoints;

namespace Progix.Modules.Partenaires.Infrastructure;

/// <summary>
/// Liens de saisie et réception des informations d'un client (décidé le 2026-12-23). Un nouveau client est créé « À vérifier » ; sur une fiche
/// existante, seuls les champs vides se remplissent et les différences deviennent des propositions ; un ICE ou une CIN déjà connu ailleurs
/// n'écrit aucune fiche. Le journal ne porte que des identifiants : jamais de jeton ni de donnée personnelle.
/// </summary>
public class ServiceInformations(PartenairesDbContext db, ILogger<ServiceInformations> journal)
{
    private const string Schema = PartenairesDbContext.Schema;

    /// <summary>Lien encore ouvert portant ce jeton, ou null : inconnu, expiré, annulé et déjà utilisé ne se distinguent pas pour l'appelant.</summary>
    public async Task<DemandeInformations?> OuvrirAsync(string? jeton, CancellationToken ct = default)
    {
        var empreinte = DemandeInformations.EmpreinteDe(jeton ?? "");
        return Ouvert(await db.DemandesInformations.AsNoTracking().FirstOrDefaultAsync(d => d.Empreinte == empreinte, ct), "ouverture");
    }

    private DemandeInformations? Ouvert(DemandeInformations? d, string geste)
    {
        var etat = d?.EtatAu(DateTime.UtcNow);
        if (etat == EtatsLien.EnAttente) return d;
        journal.LogInformation("Informations client : {Geste} refusée, lien {Lien}, état {Etat}", geste, d?.Id, etat ?? "inconnu");
        return null;
    }

    /// <summary>Enregistre un envoi. Faux si le lien n'est plus valable. Le verrou sur le lien garantit qu'un seul envoi passe.</summary>
    public async Task<bool> RecevoirAsync(string? jeton, InformationsRecues infos, CancellationToken ct = default)
    {
        var empreinte = DemandeInformations.EmpreinteDe(jeton ?? "");
        for (var essai = 1; ; essai++)
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var d = Ouvert(await db.DemandesInformations.FromSqlRaw($"SELECT * FROM {Schema}.demandes_informations WHERE \"Empreinte\" = {{0}} FOR UPDATE", empreinte).FirstOrDefaultAsync(ct), "réception");
            if (d is null) return false;
            var r = new ReceptionInformations { DemandeId = d.Id, Contenu = infos };
            d.Etat = EtatsLien.Rempli;
            d.RempliLe = r.CreatedAt;
            db.ReceptionsInformations.Add(r);
            if (await PorteurAsync(infos, d.PartenaireId, ct) is not null) r.Etat = EtatsReception.Doublon;
            else await AppliquerAsync(r, infos, d.PartenaireId, null, ct);
            try
            {
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                journal.LogInformation("Informations client : lien {Lien} rempli, réception {Reception}, état {Etat}", d.Id, r.Id, r.Etat);
                return true;
            }
            // L'identifiant vient d'être pris par une autre fiche : au second passage, il est vu comme un doublon.
            catch (DbUpdateException e) when (essai < 3 && PartenairesEndpoints.IdentifiantPris(e)) { }
        }
    }

    /// <summary>Fiche, autre que celle visée, qui porte déjà l'ICE ou la CIN reçu.</summary>
    public Task<Partenaire?> PorteurAsync(InformationsRecues infos, Guid? cible, CancellationToken ct = default) =>
        PartenairesEndpoints.TrouverDoublon(db, infos.Ice, infos.Cin, cible);

    public Task<ReceptionInformations?> VerrouillerReceptionAsync(Guid id, CancellationToken ct = default) =>
        db.ReceptionsInformations.FromSqlRaw($"SELECT * FROM {Schema}.receptions_informations WHERE \"Id\" = {{0}} FOR UPDATE", id).FirstOrDefaultAsync(ct);

    public Task<Partenaire?> VerrouillerFicheAsync(Guid id, CancellationToken ct = default) =>
        db.Partenaires.FromSqlRaw($"SELECT * FROM {Schema}.partenaires WHERE \"Id\" = {{0}} FOR UPDATE", id).FirstOrDefaultAsync(ct);

    /// <summary>Crée ou complète la fiche du client, puis ses partenaires. L'appelant enregistre, dans sa transaction.</summary>
    public async Task AppliquerAsync(ReceptionInformations r, InformationsRecues infos, Guid? cible, string? par, CancellationToken ct = default)
    {
        Partenaire client;
        if (cible is { } id && await VerrouillerFicheAsync(id, ct) is { } fiche)
        {
            client = fiche;
            Completer(r, client, infos);
        }
        else
        {
            client = new Partenaire { Provenance = Provenances.Lien, AVerifier = true };
            PartenairesEndpoints.Appliquer(client, SaisiePublique.VersFiche(infos));
            Creer(r, client);
        }

        var connus = await db.Partenaires.AsNoTracking().Where(p => p.Id != client.Id).ToListAsync(ct);
        foreach (var (_, type, recu) in SaisiePublique.Partenaires(infos))
        {
            if (Rapprocher(connus, type, recu) is { } connu)
            {
                if (r.Fiches.All(f => f.PartenaireId != connu.Id)) r.Fiches.Add(new FicheConcernee(connu.Id, FicheConcernee.Rapprochee));
                // Société du groupe : son identité suit le Paramétrage, rien n'y est proposé.
                if (connu.EntiteGroupe is not null) continue;
                foreach (var (champ, valeur, actuelle) in new[] { ("nom", recu.Nom, connu.NomAffiche), ("adresse", recu.Adresse, connu.Adresse), ("telephone", recu.Telephone, connu.Telephone), ("email", recu.Email, connu.Email) })
                    // Le nom d'une personne physique est en deux champs : il ne se remplace pas d'un bloc.
                    if (valeur is not null && !(champ == "nom" && (connu.Nature == Natures.Physique || Pareil("nom", valeur, actuelle))) && !Pareil(champ, valeur, actuelle))
                        Proposer(r, connu.Id, champ, valeur);
                continue;
            }
            var p = new Partenaire
            {
                Type = type, Nature = Natures.Autre, RaisonSociale = recu.Nom, Adresse = recu.Adresse, Telephone = recu.Telephone, Email = recu.Email,
                Provenance = Provenances.Lien, AVerifier = true,
            };
            Creer(r, p);
            connus.Add(p);
        }
        Solder(r, par);
    }

    /// <summary>La réception est traitée quand plus aucune proposition n'attend.</summary>
    public static void Solder(ReceptionInformations r, string? par)
    {
        var attend = r.Propositions.Any(p => p.Etat == Proposition.EnAttente);
        r.Etat = attend ? EtatsReception.Propositions : EtatsReception.Traitee;
        r.TraiteeLe = attend ? null : DateTime.UtcNow;
        r.TraiteePar = attend ? null : par;
    }

    private void Creer(ReceptionInformations r, Partenaire p)
    {
        db.Partenaires.Add(p);
        r.Fiches.Add(new FicheConcernee(p.Id, FicheConcernee.Creee));
    }

    private static void Proposer(ReceptionInformations r, Guid fiche, string champ, string valeur)
    {
        if (!r.Propositions.Any(p => p.PartenaireId == fiche && p.Champ == champ && p.Valeur == valeur)) r.Propositions.Add(new Proposition(Guid.NewGuid(), fiche, champ, valeur));
    }

    /// <summary>Champs vides remplis, différences proposées. Le type, l'exonération de TVA, l'attestation et l'archivage ne sont jamais touchés.</summary>
    private static void Completer(ReceptionInformations r, Partenaire p, InformationsRecues infos)
    {
        var rempli = false;
        if (p.Nature != infos.Nature) Proposer(r, p.Id, Proposition.Identite, Resume(infos));
        foreach (var c in Champs.Where(c => c.Nature is null || (c.Nature == infos.Nature && c.Nature == p.Nature)))
        {
            if (c.Recu(infos) is not { } valeur) continue;
            var actuelle = c.Lire(p);
            if (string.IsNullOrWhiteSpace(actuelle)) { c.Ecrire(p, valeur); rempli = true; }
            else if (!Pareil(c.Cle, valeur, actuelle)) Proposer(r, p.Id, c.Cle, valeur);
        }
        if (rempli) { p.AVerifier = true; p.UpdatedAt = DateTime.UtcNow; }
        r.Fiches.Add(new FicheConcernee(p.Id, rempli ? FicheConcernee.Completee : FicheConcernee.Rapprochee));
    }

    /// <summary>Écrit une proposition acceptée sur sa fiche ; renvoie un refus prêt à afficher si la fiche a changé entre-temps.</summary>
    public async Task<string?> EcrireAsync(ReceptionInformations r, Proposition x, CancellationToken ct = default)
    {
        if (await VerrouillerFicheAsync(x.PartenaireId, ct) is not { } p) return "Cette fiche n'existe plus.";
        if (p.EntiteGroupe is not null) return "La fiche d'une société du groupe suit le Paramétrage : elle ne se modifie pas ici.";
        if (x.Champ == Proposition.Identite)
        {
            if (r.Contenu is not { } infos) return "Les informations reçues ont été effacées.";
            if (await PorteurAsync(infos, p.Id, ct) is { } autre) return $"Cet identifiant appartient déjà à {autre.NomAffiche}.";
            PartenairesEndpoints.Appliquer(p, SaisiePublique.VersFiche(infos) with
            {
                Type = p.Type, Adresse = p.Adresse, Ville = p.Ville, Telephone = p.Telephone, Email = p.Email,
                ExonereTva = p.ExonereTva, AttestationNumero = p.AttestationNumero, AttestationExpiration = p.AttestationExpiration,
            });
        }
        else if (x.Champ == "nom")
        {
            if (p.Nature == Natures.Physique) return "Cette fiche est maintenant celle d'une personne physique : modifiez son nom dans la fiche.";
            p.RaisonSociale = x.Valeur;
        }
        else
        {
            var c = Champs.First(c => c.Cle == x.Champ);
            if (c.Nature is not null && c.Nature != p.Nature) return "La catégorie de cette fiche a changé : ce champ ne s'y applique plus.";
            if (x.Champ is "ice" or "cin" && await PartenairesEndpoints.TrouverDoublon(db, x.Champ == "ice" ? x.Valeur : null, x.Champ == "cin" ? x.Valeur : null, p.Id) is { } autre)
                return $"Cet identifiant appartient déjà à {autre.NomAffiche}.";
            c.Ecrire(p, x.Valeur);
        }
        p.UpdatedAt = DateTime.UtcNow;
        return null;
    }

    /// <summary>Valeur actuelle d'un champ, à montrer en face de la proposition.</summary>
    public static string? Actuelle(Partenaire p, string champ) =>
        champ == Proposition.Identite ? $"{(p.Nature == Natures.Morale ? "Personne morale" : p.Nature == Natures.Physique ? "Personne physique" : "Autre")} : {p.NomAffiche}"
        : champ == "nom" ? p.NomAffiche : Champs.FirstOrDefault(c => c.Cle == champ)?.Lire(p);

    private static string Resume(InformationsRecues i) => i.Nature == Natures.Morale
        ? $"Personne morale : {Suite(i.RaisonSociale, Avec("ICE", i.Ice), Avec("RC", i.Rc), Avec("IF", i.IdentifiantFiscal), Avec("Patente", i.Patente))}"
        : $"Personne physique : {Suite($"{i.Civilite} {i.Prenom} {i.NomFamille}".Trim(), Avec("CIN", i.Cin), i.Nationalite, i.DateNaissance is { } d ? $"né(e) le {d:dd/MM/yyyy}" : null, Avec("à", i.LieuNaissance))}";
    private static string? Avec(string libelle, string? v) => v is null ? null : $"{libelle} {v}";
    private static string Suite(params string?[] x) => string.Join(", ", x.Where(v => v is not null));

    private static Partenaire? Rapprocher(List<Partenaire> connus, string type, PartenaireRecu recu)
    {
        var nom = DoublonsPartenaires.NomNormalise(recu.Nom);
        var tel = DoublonsPartenaires.Chiffres(recu.Telephone);
        // Même règle que les doublons probables d'une fiche (BUSINESS_RULES 3).
        bool MemeNom(Partenaire p) => nom.Length >= DoublonsPartenaires.LongueurNomMin && DoublonsPartenaires.ClesNom(p).Contains(nom);
        bool MemeTel(Partenaire p) => tel.Length >= DoublonsPartenaires.ChiffresTelephone && DoublonsPartenaires.Chiffres(p.Telephone) == tel;
        // Le plus sûr d'abord : même nom et même métier, même nom, puis même téléphone.
        return connus.FirstOrDefault(p => p.Type == type && MemeNom(p)) ?? connus.FirstOrDefault(MemeNom)
            ?? connus.FirstOrDefault(p => p.Type == type && MemeTel(p)) ?? connus.FirstOrDefault(MemeTel);
    }

    /// <summary>Même valeur à la casse, aux accents et à la ponctuation près ; un téléphone se compare sur ses neuf derniers chiffres.</summary>
    internal static bool Pareil(string champ, string recue, string? actuelle)
    {
        if (champ == "telephone") return DoublonsPartenaires.Chiffres(recue) == DoublonsPartenaires.Chiffres(actuelle);
        if (champ == "email") return string.Equals(recue, actuelle?.Trim(), StringComparison.OrdinalIgnoreCase);
        return Plier(recue) == Plier(actuelle);
    }

    private static string Plier(string? s) => new((s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit).ToArray());

    private sealed record Champ(string Cle, string? Nature, Func<InformationsRecues, string?> Recu, Func<Partenaire, string?> Lire, Action<Partenaire, string> Ecrire);

    private static readonly Champ[] Champs =
    [
        new("raisonSociale", Natures.Morale, i => i.RaisonSociale, p => p.RaisonSociale, (p, v) => p.RaisonSociale = v),
        new("ice", Natures.Morale, i => i.Ice, p => p.Ice, (p, v) => p.Ice = v),
        new("rc", Natures.Morale, i => i.Rc, p => p.Rc, (p, v) => p.Rc = v),
        new("identifiantFiscal", Natures.Morale, i => i.IdentifiantFiscal, p => p.IdentifiantFiscal, (p, v) => p.IdentifiantFiscal = v),
        new("patente", Natures.Morale, i => i.Patente, p => p.Patente, (p, v) => p.Patente = v),
        new("civilite", Natures.Physique, i => i.Civilite, p => p.Civilite, (p, v) => p.Civilite = v),
        new("prenom", Natures.Physique, i => i.Prenom, p => p.Prenom, (p, v) => p.Prenom = v),
        new("nomFamille", Natures.Physique, i => i.NomFamille, p => p.Nom, (p, v) => p.Nom = v),
        new("cin", Natures.Physique, i => i.Cin, p => p.Cin, (p, v) => p.Cin = v),
        new("nationalite", Natures.Physique, i => i.Nationalite, p => p.Nationalite, (p, v) => p.Nationalite = v),
        new("dateNaissance", Natures.Physique, i => i.DateNaissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), p => p.DateNaissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            (p, v) => p.DateNaissance = DateOnly.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture)),
        new("lieuNaissance", Natures.Physique, i => i.LieuNaissance, p => p.LieuNaissance, (p, v) => p.LieuNaissance = v),
        new("adresse", null, i => i.Adresse, p => p.Adresse, (p, v) => p.Adresse = v),
        new("ville", null, i => i.Ville, p => p.Ville, (p, v) => p.Ville = v),
        new("telephone", null, i => i.Telephone, p => p.Telephone, (p, v) => p.Telephone = v),
        new("email", null, i => i.Email, p => p.Email, (p, v) => p.Email = v),
    ];
}

/// <summary>Efface les données d'une réception trente jours après son traitement ; l'état, les dates et les fiches concernées restent.</summary>
public class PurgeReceptions(PartenairesDbContext db, ILogger<PurgeReceptions> journal)
{
    public async Task<int> ExecuterAsync()
    {
        var limite = DateTime.UtcNow.AddDays(-ReceptionInformations.JoursDeConservation);
        var aPurger = await db.ReceptionsInformations.Where(r => r.Contenu != null && r.TraiteeLe != null && r.TraiteeLe < limite).Take(500).ToListAsync();
        foreach (var r in aPurger) { r.Contenu = null; r.Propositions = []; }
        await db.SaveChangesAsync();
        journal.LogInformation("Purge des informations client : {Nombre} réceptions effacées.", aPurger.Count);
        return aPurger.Count;
    }
}
