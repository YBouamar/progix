using System.Text.Json;
using Progix.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Progix.Modules.Devis.Domain;

namespace Progix.Modules.Devis.Infrastructure;

public class DevisDbContext(DbContextOptions<DevisDbContext> options) : DbContext(options)
{
    public const string Schema = "devis";

    public DbSet<DevisEntete> Devis => Set<DevisEntete>();
    public DbSet<LigneDevis> Lignes => Set<LigneDevis>();
    public DbSet<EvenementDevis> Evenements => Set<EvenementDevis>();
    public DbSet<CompteurDevis> Compteurs => Set<CompteurDevis>();
    public DbSet<ParametresDevis> Parametres => Set<ParametresDevis>();
    public DbSet<EcartExecution> EcartsExecution => Set<EcartExecution>();
    public DbSet<AccordDepassement> AccordsDepassement => Set<AccordDepassement>();
    public DbSet<PreExecution> PreExecutions => Set<PreExecution>();

    /// <summary>Paramètres en vigueur ; sans réglage enregistré, les valeurs d'origine.</summary>
    public async Task<ParametresDevis> ParametresAsync(CancellationToken ct = default) =>
        await Parametres.AsNoTracking().FirstOrDefaultAsync(ct) is { } p
            ? p.Forfaits is { Count: > 0 } ? p : WithForfaits(p)
            : new ParametresDevis { Modalites = ParametresDevis.ModalitesParDefaut, Echeances = ParametresDevis.EcheancesParDefaut(), Forfaits = ParametresDevis.ForfaitsParDefaut() };

    // Paramètres enregistrés avant la grille des forfaits : la grille d'origine s'applique.
    private static ParametresDevis WithForfaits(ParametresDevis p) { p.Forfaits = ParametresDevis.ForfaitsParDefaut(); return p; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        builder.Entity<DevisEntete>(b =>
        {
            b.ToTable("devis");
            b.Ignore(d => d.Echeance);
            b.Property(d => d.Numero).HasMaxLength(20);
            b.Property(d => d.Entite).HasMaxLength(5);
            b.HasIndex(d => new { d.Entite, d.Numero, d.Version }).IsUnique();
            b.HasIndex(d => d.ProjetId);
            b.Property(d => d.Etat).HasMaxLength(20);
            b.Property(d => d.SignePar).HasMaxLength(200);
            b.Property(d => d.Jeton).HasMaxLength(64);
            b.HasIndex(d => d.Jeton).IsUnique();
            b.Property(d => d.CommercialNom).HasMaxLength(200);
            b.Property(d => d.IngenieurNom).HasMaxLength(200);
            b.Property(d => d.RemiseMotif).HasMaxLength(500);
            b.Property(d => d.ModalitesContrat).HasMaxLength(4000);
            b.Property(d => d.CreePar).HasMaxLength(200);
            foreach (var p in new[] { nameof(DevisEntete.RemiseM2), nameof(DevisEntete.Forfait), nameof(DevisEntete.SurfaceTotale),
                         nameof(DevisEntete.TotalHT), nameof(DevisEntete.RemiseTotale), nameof(DevisEntete.NetHT), nameof(DevisEntete.Tva), nameof(DevisEntete.TotalTTC) })
                b.Property(p).HasPrecision(14, 2);
            b.Property(d => d.CoefficientPoutre).HasPrecision(8, 3);
            b.OwnsMany(d => d.Echeances, e => e.ToJson());
            b.Property(d => d.ValidePar).HasMaxLength(200);
            b.Property(d => d.AnnuleMotif).HasMaxLength(500);
            b.HasMany(d => d.Evenements).WithOne().HasForeignKey(e => e.DevisId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(d => d.Lignes).WithOne().HasForeignKey(l => l.DevisId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<LigneDevis>(b =>
        {
            b.ToTable("lignes");
            b.Property(l => l.Reference).HasMaxLength(30);
            b.Property(l => l.Emplacement).HasMaxLength(200);
            b.Property(l => l.Surface).HasPrecision(12, 2);
            b.Property(l => l.RatioActif).HasPrecision(8, 3);
            b.Property(l => l.RatioPassif).HasPrecision(8, 3);
            b.Property(l => l.RatioPassifMoyen).HasPrecision(8, 2);
            b.Property(l => l.EtageCommun).HasDefaultValue(true);
            b.Property(l => l.MontantHT).HasPrecision(14, 2);
            b.Property(l => l.RemiseM2).HasPrecision(14, 2);
            b.Ignore(l => l.PrixUnitaire);
            b.Ignore(l => l.PrixNet);
            b.Ignore(l => l.MontantNet);
            ColonnePoutres(b.Property(l => l.Poutres));
            b.OwnsMany(l => l.Systemes, s => s.ToJson());
        });
        builder.Entity<EvenementDevis>(b =>
        {
            b.ToTable("evenements");
            b.Property(e => e.Quoi).HasMaxLength(600);
            b.Property(e => e.Qui).HasMaxLength(200);
        });
        builder.Entity<ParametresDevis>(b =>
        {
            b.ToTable("parametres");
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Modalites).HasMaxLength(4000);
            b.Property(x => x.ModifiePar).HasMaxLength(200);
            b.Property(x => x.CoefficientPoutre).HasPrecision(8, 3).HasDefaultValue(Domain.Poutres.CoefficientParDefaut).HasSentinel(0m);
            b.OwnsMany(x => x.Echeances, e => e.ToJson());
            b.OwnsMany(x => x.Forfaits, e => e.ToJson());
        });
        // Écarts entre le devis validé et l'exécution (décidé le 2026-12-17), un par dalle (ou total du projet) et par grandeur.
        builder.Entity<EcartExecution>(b =>
        {
            b.ToTable("ecarts_execution");
            b.HasIndex(e => new { e.ProjetId, e.DalleId, e.Nature }).IsUnique();
            b.Property(e => e.Nature).HasMaxLength(20);
            b.Property(e => e.Source).HasMaxLength(20);
            b.Property(e => e.ValeurDevis).HasPrecision(14, 2);
            b.Property(e => e.ValeurExecution).HasPrecision(14, 2);
            b.Ignore(e => e.Hausse);
            b.Ignore(e => e.Justifie);
            b.OwnsMany(e => e.Motifs, m => { m.ToJson(); });
        });
        // Accords donnés sur un dépassement du devis (décidé le 2026-12-25) : historique, rien ne s'y modifie.
        builder.Entity<AccordDepassement>(b =>
        {
            b.ToTable("accords_depassement");
            b.HasIndex(a => new { a.ProjetId, a.DalleId });
            b.HasIndex(a => a.CreatedAt);
            b.Property(a => a.MontantDevis).HasPrecision(14, 2);
            b.Property(a => a.MontantPreExecution).HasPrecision(14, 2);
            b.Property(a => a.ValidePar).HasMaxLength(200);
            b.Property(a => a.Commentaire).HasMaxLength(1000);
        });
        builder.Entity<PreExecution>(b =>
        {
            b.ToTable("pre_executions");
            b.HasIndex(p => p.ProjetId).IsUnique();
            b.Property(p => p.DevisNumero).HasMaxLength(20);
            b.Property(p => p.Etat).HasMaxLength(20);
            b.Property(p => p.CreePar).HasMaxLength(200);
            b.Property(p => p.ValideePar).HasMaxLength(200);
            foreach (var p in new[] { nameof(PreExecution.Forfait), nameof(PreExecution.SurfaceTotale), nameof(PreExecution.TotalHT) })
                b.Property(p).HasPrecision(14, 2);
            b.Property(p => p.CoefficientPoutre).HasPrecision(8, 3);
            b.HasMany(p => p.Lignes).WithOne().HasForeignKey(l => l.PreExecutionId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<LignePreExecution>(b =>
        {
            b.ToTable("lignes_pre_execution");
            b.Property(l => l.Reference).HasMaxLength(30);
            b.Property(l => l.Emplacement).HasMaxLength(200);
            b.Property(l => l.Surface).HasPrecision(12, 2);
            b.Property(l => l.SurfaceSaisie).HasPrecision(12, 2);
            b.Property(l => l.RatioActif).HasPrecision(8, 3);
            b.Property(l => l.RatioPassif).HasPrecision(8, 3);
            b.Property(l => l.MontantHT).HasPrecision(14, 2);
            b.OwnsMany(l => l.Systemes, s => s.ToJson());
            ColonnePoutres(b.Property(l => l.Poutres));
        });
        builder.Entity<CompteurDevis>(b =>
        {
            b.ToTable("compteurs");
            b.HasKey(c => c.Cle);
            b.Property(c => c.Cle).HasMaxLength(40);
        });
    }

    /// <summary>Les poutres d'une ligne tiennent dans une colonne JSON, comparées et copiées par leur contenu.</summary>
    private static void ColonnePoutres(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<List<PoutreLigne>> p)
    {
        p.HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(v => Ecrire(v), s => Lire(s), new ValueComparer<List<PoutreLigne>>((a, b) => Ecrire(a) == Ecrire(b), v => Ecrire(v).GetHashCode(), v => Lire(Ecrire(v))));
    }

    private static string Ecrire(List<PoutreLigne>? v) => JsonSerializer.Serialize(v ?? []);

    private static List<PoutreLigne> Lire(string s) => JsonSerializer.Deserialize<List<PoutreLigne>>(s) ?? [];

    /// <summary>Un devis envoyé dont l'échéance est passée devient expiré.</summary>
    public Task ExpirerAsync(CancellationToken ct = default)
    {
        var aujourdhui = HeureMaroc.Aujourdhui;
        return Database.ExecuteSqlAsync($"""
            UPDATE devis.devis SET "Etat" = 'expire' WHERE "Etat" = 'envoye' AND "DateDevis" + "DureeValidite" < {aujourdhui}
            """, ct);
    }

    /// <summary>Recale un compteur sur le plus grand numéro déjà attribué, sans jamais le faire reculer.</summary>
    public Task RecalerAsync(string cle, int minimum, CancellationToken ct = default) =>
        Database.ExecuteSqlAsync($"""
            INSERT INTO devis.compteurs ("Cle", "Valeur") VALUES ({cle}, {minimum})
            ON CONFLICT ("Cle") DO UPDATE SET "Valeur" = GREATEST(devis.compteurs."Valeur", {minimum})
            """, ct);

    public async Task<int> NumeroSuivantAsync(string cle, CancellationToken ct = default)
    {
        var r = await Database.SqlQuery<int>($"""
            INSERT INTO devis.compteurs ("Cle", "Valeur") VALUES ({cle}, 1)
            ON CONFLICT ("Cle") DO UPDATE SET "Valeur" = devis.compteurs."Valeur" + 1
            RETURNING "Valeur"
            """).ToListAsync(ct);
        return r[0];
    }
}

public class DevisDbContextFactory : IDesignTimeDbContextFactory<DevisDbContext>
{
    public DevisDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<DevisDbContext>()
            .UseNpgsql("Host=localhost;Database=progix;Username=progix;Password=progix",
                o => o.MigrationsHistoryTable("__ef_migrations", DevisDbContext.Schema))
            .Options);
}
