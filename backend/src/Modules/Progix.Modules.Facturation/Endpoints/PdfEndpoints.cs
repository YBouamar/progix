using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Progix.Modules.Facturation.Infrastructure;
using Progix.Modules.Facturation.Pdf;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

/// <summary>Corps de la demande de signature. Le mot de passe n'est plus demandé : le champ reste accepté et ignoré.</summary>
public record SignatureInput(string? MotDePasse = null);

public static class PdfEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").WithTags("Documents PDF").RequireAuthorization();

        g.MapGet("/factures/{id:guid}/pdf", async (Guid id, FacturationDbContext db, IProjetsLookup projets, IConfiguration config) =>
        {
            var f = await db.Factures.AsNoTracking().Include(x => x.Lignes).Include(x => x.Reajustements).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            var e = await db.Entites.AsNoTracking().FirstOrDefaultAsync(x => x.Code == f.Entite);
            if (e is null) return Results.Conflict(new { message = "L'entité émettrice n'est pas paramétrée." });
            // Dates de livraison : celles des bons rattachés aux dalles facturées.
            var dalles = f.Lignes.Where(l => l.DalleId != null).Select(l => l.DalleId!.Value).ToList();
            var livraisons = dalles.Count == 0 ? [] : await db.BonsLivraison.AsNoTracking().Where(b => b.Lignes.Any(l => dalles.Contains(l.DalleId))).Select(b => b.DateLivraison).ToListAsync();
            if (f.Jeton is null) return NonSigne();
            // Projet d'une autre activité : la désignation des lignes reprend l'activité (lot 4).
            var activite = f.ProjetId is { } pid && await projets.ProjetAsync(pid) is { HorsPostTension: true } pr ? pr.ActiviteLibelle ?? "Zone" : null;
            return Results.File(DocumentsPdf.Facture(f, e, livraisons, Lien(config, f.Jeton), activite), "application/pdf", $"{NomFichier(f.Numero)}.pdf");
        });

        // Reçu de paiement ou de remboursement : imprimable par les rôles qui voient les chiffres financiers.
        app.MapGet("/api/encaissements/{id:guid}/recu", async (Guid id, FacturationDbContext db, IConfiguration config) =>
        {
            var x = await db.Encaissements.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id);
            if (x is null) return Results.NotFound();
            if (x.NumeroRecu is null || x.Jeton is null) return Results.Conflict(new { message = "Ce règlement n'a pas de reçu signé." });
            var e = await db.Entites.AsNoTracking().FirstOrDefaultAsync(v => v.Code == x.Entite);
            if (e is null) return Results.Conflict(new { message = "L'entité émettrice n'est pas paramétrée." });
            // Règlement d'avant le suivi par dalle : le reçu rappelle la facture réglée.
            var facture = x.FactureId is Guid fid ? await db.Factures.AsNoTracking().FirstOrDefaultAsync(v => v.Id == fid) : null;
            return Results.File(DocumentsPdf.Recu(x, facture, e, Lien(config, x.Jeton)), "application/pdf", $"{x.NumeroRecu}.pdf");
        }).WithTags("Documents PDF").RequireAuthorization().Exige(Droits.Paiements);

        // Signature électronique par la personne connectée, exigée avant toute impression ou tout envoi. Le mot de passe n'est plus demandé.
        g.MapPost("/factures/{id:guid}/signer", async (Guid id, SignatureInput input, FacturationDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var f = await db.Factures.Include(x => x.Lignes).Include(x => x.Avoirs).Include(x => x.Reajustements).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (f.Jeton is not null) return Results.Conflict(new { message = "Cette facture est déjà signée." });
            f.SignePar = user.UserName(); f.SigneLe = DateTime.UtcNow; f.Jeton = NouveauJeton();
            await db.SaveChangesAsync();
            await db.ImputerAsync([f]);
            return await FacturesEndpoints.ReponseAsync(db, f);
        });

        g.MapPost("/avoirs/{id:guid}/signer", async (Guid id, SignatureInput input, FacturationDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var a = await db.Avoirs.FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (a.Jeton is not null) return Results.Conflict(new { message = "Cet avoir est déjà signé." });
            a.SignePar = user.UserName(); a.SigneLe = DateTime.UtcNow; a.Jeton = NouveauJeton();
            await db.SaveChangesAsync();
            var f = await db.Factures.AsNoTracking().Include(x => x.Lignes).Include(x => x.Avoirs).Include(x => x.Reajustements).FirstAsync(x => x.Id == a.FactureId);
            await db.ImputerAsync([f]);
            return await FacturesEndpoints.ReponseAsync(db, f);
        });

        g.MapPost("/livraisons/{id:guid}/signer", async (Guid id, SignatureInput input, FacturationDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var b = await db.BonsLivraison.FirstOrDefaultAsync(x => x.Id == id);
            if (b is null) return Results.NotFound();
            if (b.Jeton is not null) return Results.Conflict(new { message = "Ce bon de livraison est déjà signé." });
            b.SignePar = user.UserName(); b.SigneLe = DateTime.UtcNow; b.Jeton = NouveauJeton();
            await db.SaveChangesAsync();
            return Results.Ok(new { id = b.Id, signePar = b.SignePar, signeLe = b.SigneLe });
        });

        g.MapGet("/livraisons/{id:guid}/pdf", async (Guid id, FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IConfiguration config) =>
        {
            var b = await db.BonsLivraison.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
            if (b is null) return Results.NotFound();
            if (b.Jeton is null) return NonSigne();
            var e = await db.Entites.AsNoTracking().FirstOrDefaultAsync(x => x.Code == b.Entite);
            var p = await projets.ProjetAsync(b.ProjetId);
            var client = p is null ? null : await partenaires.LegalAsync(p.ClientId);
            if (e is null || p is null || client is null) return Results.Conflict(new { message = "Projet, client ou entité introuvable pour ce bon." });
            return Results.File(DocumentsPdf.Livraison(b, p, client, e, Lien(config, b.Jeton)), "application/pdf", $"{b.Numero}.pdf");
        });

        // Le PDF d'un devis est ouvert aux rôles qui voient les devis. Un brouillon s'imprime aussi, comme document de travail non signé,
        // pour relecture avant l'envoi ; un devis envoyé, lui, doit être signé avant d'être imprimé.
        // « apercu » : le PDF s'affiche dans la page (étape « Impression et envoi » de la fiche du devis) au lieu de se télécharger.
        app.MapGet("/api/devis/{id:guid}/pdf", async (Guid id, bool? apercu, FacturationDbContext db, IDevisDocuments devis, IProjetsLookup projets, IPartenairesLookup partenaires, IConfiguration config) =>
        {
            var d = await devis.DocumentAsync(id);
            if (d is null) return Results.NotFound();
            if (d.Jeton is null && d.Etat != "brouillon") return NonSigne();
            var e = await db.Entites.AsNoTracking().FirstOrDefaultAsync(x => x.Code == d.Entite);
            var p = await projets.ProjetAsync(d.ProjetId);
            var client = p is null ? null : await partenaires.LegalAsync(p.ClientId);
            if (e is null || p is null || client is null) return Results.Conflict(new { message = "Projet, client ou entité introuvable pour ce devis." });
            return Results.File(DocumentsPdf.Devis(d, p, client, e, d.Jeton is null ? "" : Lien(config, d.Jeton)), "application/pdf",
                apercu == true ? null : d.Jeton is null ? $"{d.Numero}-v{d.Version}-brouillon.pdf" : $"{d.Numero}-v{d.Version}.pdf");
        }).WithTags("Documents PDF").RequireAuthorization().Exige(Droits.Devis);

        // Dossier du devis à remettre au client : le devis, ses conditions d'offre et les documents joints, dans un fichier ZIP.
        // Mêmes règles que le PDF : brouillon (document de travail) ou devis signé.
        app.MapGet("/api/devis/{id:guid}/dossier.zip", async (Guid id, FacturationDbContext db, IDevisDocuments devis, IProjetsLookup projets, IPartenairesLookup partenaires,
            IFichiersContenu fichiers, IConfiguration config, CancellationToken ct) =>
        {
            var d = await devis.DocumentAsync(id, ct);
            if (d is null) return Results.NotFound();
            if (d.Jeton is null && d.Etat != "brouillon") return NonSigne();
            var e = await db.Entites.AsNoTracking().FirstOrDefaultAsync(x => x.Code == d.Entite, ct);
            var p = await projets.ProjetAsync(d.ProjetId, ct: ct);
            var client = p is null ? null : await partenaires.LegalAsync(p.ClientId);
            if (e is null || p is null || client is null) return Results.Conflict(new { message = "Projet, client ou entité introuvable pour ce devis." });

            var lien = d.Jeton is null ? "" : Lien(config, d.Jeton);
            var nom = d.Jeton is null ? $"{d.Numero}-v{d.Version}-brouillon" : $"{d.Numero}-v{d.Version}";
            var tampon = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(tampon, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                async Task Ajouter(string chemin, byte[] contenu)
                {
                    await using var entree = zip.CreateEntry(chemin, System.IO.Compression.CompressionLevel.Optimal).Open();
                    await entree.WriteAsync(contenu, ct);
                }
                await Ajouter($"{nom}.pdf", DocumentsPdf.Devis(d, p, client, e, lien, DocumentsPdf.PartieDevis.DevisSeul));
                await Ajouter($"{nom}-conditions-offre.pdf", DocumentsPdf.Devis(d, p, client, e, lien, DocumentsPdf.PartieDevis.ConditionsSeules));
                // Dossier de l'offre, du plus ancien au plus récent ; deux fichiers du même nom gardent chacun leur place.
                // Le Dossier Phase Devis (documents de travail internes) n'y entre jamais.
                var pris = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in (await fichiers.ListerAsync(IDevisDocuments.ContexteDocuments, id, null, ct)).Reverse())
                {
                    if (await fichiers.LireAsync(IDevisDocuments.ContexteDocuments, f.Id, ct) is not { } lu) continue;
                    var propre = NomDeFichier(f.Nom);
                    var chemin = propre;
                    for (var n = 2; !pris.Add(chemin); n++) chemin = $"{Path.GetFileNameWithoutExtension(propre)} ({n}){Path.GetExtension(propre)}";
                    await Ajouter($"Dossier de l'offre/{chemin}", lu.Contenu.ToArray());
                }
            }
            return Results.File(tampon.ToArray(), "application/zip", NomDossierDevis(d.Numero, p.Libelle) + ".zip");
        }).WithTags("Documents PDF").RequireAuthorization().Exige(Droits.Devis);

        // Vérification publique d'un document signé, atteinte par son QR code : aucun compte n'est nécessaire, seul le jeton du document donne accès.
        app.MapGet("/api/verification/{jeton}", async (string jeton, IEnumerable<IVerificationDocuments> sources) =>
        {
            foreach (var source in sources)
                if (await source.TrouverAsync(jeton) is { } d)
                    return Results.Ok(new { type = d.Type, numero = d.Numero, entite = d.Entite, lignes = d.Lignes.Select(l => new { label = l.Key, valeur = l.Value }), signePar = d.SignePar, signeLe = d.SigneLe, annule = d.Annule });
            return Results.NotFound(new { message = "Aucun document ne correspond à ce code." });
        }).WithTags("Documents PDF").AllowAnonymous();

        g.MapGet("/avoirs/{id:guid}/pdf", async (Guid id, FacturationDbContext db, IConfiguration config) =>
        {
            var a = await db.Avoirs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var f = await db.Factures.AsNoTracking().FirstAsync(x => x.Id == a.FactureId);
            var e = await db.Entites.AsNoTracking().FirstOrDefaultAsync(x => x.Code == a.Entite);
            if (e is null) return Results.Conflict(new { message = "L'entité émettrice n'est pas paramétrée." });
            if (a.Jeton is null) return NonSigne();
            return Results.File(DocumentsPdf.Avoir(a, f, e, Lien(config, a.Jeton)), "application/pdf", $"{NomFichier(a.Numero)}.pdf");
        });
    }

    /// <summary>Nom de fichier tiré d'un numéro saisi à la main (2026-12-17) : une barre oblique ou un caractère interdit devient un tiret.</summary>
    internal static string NomFichier(string numero) =>
        string.Concat(numero.Select(c => c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || char.IsControl(c) ? '-' : c));

    public static string NouveauJeton() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    public static string Lien(IConfiguration config, string jeton) => $"{(config["App:PublicUrl"] ?? "http://localhost:3000").TrimEnd('/')}/verification/{jeton}";
    private static IResult NonSigne() => Results.Conflict(new { message = "Ce document n'est pas encore signé : signez-le avant de l'imprimer ou de l'envoyer." 
});

    /// <summary>Nom du dossier ZIP d'un devis : « DEV_00012-2026 Nom du projet » (numéro d'offre DEV-00012-2026, sans la version).</summary>
    internal static string NomDossierDevis(string numero, string projet)
    {
        var parts = numero.Split('-');
        var base_ = parts.Length == 3 ? $"{parts[0]}_{parts[1]}-{parts[2]}" : numero.Replace('-', '_');
        // Le nom du projet entre en entier : les caractères interdits dans un nom de fichier deviennent « _ » (un « / » ne coupe pas le nom).
        var interdits = Path.GetInvalidFileNameChars().Concat(['/', (char)92, ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var nom = string.Concat($"{base_} {projet}".Select(c => interdits.Contains(c) ? '_' : c)).Trim();
        return nom.Length == 0 ? "devis" : nom;
    }

    /// <summary>Nom d'un fichier joint tel qu'il entre dans un ZIP : sans dossier ni caractère interdit.</summary>
    internal static string NomDeFichier(string nom)
    {
        var interdits = Path.GetInvalidFileNameChars().Concat(['/', (char)92, ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var propre = string.Concat(nom.Split('/', (char)92).Last().Select(c => interdits.Contains(c) ? '_' : c)).Trim();
        return propre.Length == 0 ? "document" : propre;
    }
}
