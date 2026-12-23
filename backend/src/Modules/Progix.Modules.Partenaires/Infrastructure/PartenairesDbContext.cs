using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Progix.Modules.Partenaires.Domain;

namespace Progix.Modules.Partenaires.Infrastructure;

public class PartenairesDbContext(DbContextOptions<PartenairesDbContext> options) : DbContext(options)
{
    public const string Schema = "partenaires";

    public DbSet<Partenaire> Partenaires => Set<Partenaire>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<DemandeInformations> DemandesInformations => Set<DemandeInformations>();
    public DbSet<ReceptionInformations> ReceptionsInformations => Set<ReceptionInformations>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        builder.Entity<Partenaire>(b =>
        {
            b.ToTable("partenaires");
            b.Ignore(p => p.NomAffiche);
            b.Property(p => p.Type).HasMaxLength(30);
            b.Property(p => p.Nature).HasMaxLength(10);
            b.Property(p => p.RaisonSociale).HasMaxLength(200);
            b.Property(p => p.Ice).HasMaxLength(20);
            b.Property(p => p.Rc).HasMaxLength(50);
            b.Property(p => p.IdentifiantFiscal).HasMaxLength(30);
            b.Property(p => p.Patente).HasMaxLength(30);
            b.Property(p => p.Civilite).HasMaxLength(10);
            b.Property(p => p.Nom).HasMaxLength(100);
            b.Property(p => p.Prenom).HasMaxLength(100);
            b.Property(p => p.Cin).HasMaxLength(20);
            b.Property(p => p.Nationalite).HasMaxLength(60);
            b.Property(p => p.LieuNaissance).HasMaxLength(100);
            b.Property(p => p.Adresse).HasMaxLength(300);
            b.Property(p => p.Ville).HasMaxLength(100);
            b.Property(p => p.Telephone).HasMaxLength(30);
            b.Property(p => p.Email).HasMaxLength(200);
            // Contrôle de doublon : un ICE ou une CIN ne peut exister qu'une fois.
            b.HasIndex(p => p.Ice).IsUnique().HasFilter("\"Ice\" IS NOT NULL");
            b.HasIndex(p => p.Cin).IsUnique().HasFilter("\"Cin\" IS NOT NULL");
            b.HasIndex(p => p.Type);
            b.Property(p => p.EntiteGroupe).HasMaxLength(10);
            b.HasIndex(p => p.EntiteGroupe).IsUnique().HasFilter("\"EntiteGroupe\" IS NOT NULL");
            b.Property(p => p.Provenance).HasMaxLength(20);
            b.Property(p => p.VerifiePar).HasMaxLength(200);
            b.HasIndex(p => p.AVerifier).HasFilter("\"AVerifier\"");
            b.HasMany(p => p.Contacts).WithOne().HasForeignKey(c => c.PartenaireId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Contact>(b =>
        {
            b.ToTable("contacts");
            b.Property(c => c.Nom).HasMaxLength(200);
            b.Property(c => c.Fonction).HasMaxLength(100);
            b.Property(c => c.Telephone).HasMaxLength(30);
            b.Property(c => c.Email).HasMaxLength(200);
        });
        builder.Entity<DemandeInformations>(b =>
        {
            b.ToTable("demandes_informations");
            b.Property(d => d.Empreinte).HasMaxLength(64);
            b.HasIndex(d => d.Empreinte).IsUnique();
            b.Property(d => d.Repere).HasMaxLength(200);
            b.Property(d => d.Etat).HasMaxLength(20);
            b.Property(d => d.CreePar).HasMaxLength(200);
            b.Property(d => d.AnnulePar).HasMaxLength(200);
            b.HasIndex(d => d.PartenaireId);
            b.HasOne<Partenaire>().WithMany().HasForeignKey(d => d.PartenaireId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ReceptionInformations>(b =>
        {
            b.ToTable("receptions_informations");
            b.Property(r => r.Etat).HasMaxLength(20);
            b.Property(r => r.TraiteePar).HasMaxLength(200);
            b.Property(r => r.Contenu).HasColumnType("jsonb").HasConversion(c => Json(c), s => DeJson<InformationsRecues>(s));
            b.Property(r => r.Propositions).HasColumnType("jsonb").HasConversion(c => Json(c), s => DeJson<List<Proposition>>(s), Listes<Proposition>());
            b.Property(r => r.Fiches).HasColumnType("jsonb").HasConversion(c => Json(c), s => DeJson<List<FicheConcernee>>(s), Listes<FicheConcernee>());
            // Un lien ne reçoit qu'un envoi : la base le garantit aussi.
            b.HasIndex(r => r.DemandeId).IsUnique();
            b.HasIndex(r => r.Etat);
            b.HasOne<DemandeInformations>().WithMany().HasForeignKey(r => r.DemandeId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static string Json<T>(T valeur) => JsonSerializer.Serialize(valeur, JsonSerializerOptions.Default);
    private static T DeJson<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Default)!;
    private static ValueComparer<List<T>> Listes<T>() => new((a, b) => a!.SequenceEqual(b!), l => l.Count, l => l.ToList());
}

public class PartenairesDbContextFactory : IDesignTimeDbContextFactory<PartenairesDbContext>
{
    public PartenairesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PartenairesDbContext>()
            .UseNpgsql("Host=localhost;Database=progix;Username=progix;Password=progix",
                o => o.MigrationsHistoryTable("__ef_migrations", PartenairesDbContext.Schema))
            .Options);
}
