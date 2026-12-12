using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrixVenteParEntite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PrixVente",
                schema: "negoce",
                table: "situations_stock",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            // Reprise : chaque entité reçoit le prix de vente public que portait l'article ; une situation manquante est créée.
            migrationBuilder.Sql(@"
INSERT INTO negoce.situations_stock (""Id"", ""ArticleId"", ""Entite"", ""CoutMoyen"", ""SeuilAlerte"", ""VersionStock"", ""PrixVente"", ""CreatedAt"")
SELECT gen_random_uuid(), a.""Id"", e.code, 0, 0, 0, 0, now()
FROM negoce.articles a CROSS JOIN (VALUES ('APT'), ('BBR')) AS e(code)
WHERE NOT EXISTS (SELECT 1 FROM negoce.situations_stock s WHERE s.""ArticleId"" = a.""Id"" AND s.""Entite"" = e.code);
UPDATE negoce.situations_stock s SET ""PrixVente"" = a.""PrixVente"" FROM negoce.articles a WHERE a.""Id"" = s.""ArticleId"";");

            migrationBuilder.DropColumn(
                name: "PrixVente",
                schema: "negoce",
                table: "articles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PrixVente",
                schema: "negoce",
                table: "articles",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            // Retour à un prix unique : celui d'Africa PT.
            migrationBuilder.Sql(@"
UPDATE negoce.articles a SET ""PrixVente"" = s.""PrixVente"" FROM negoce.situations_stock s WHERE s.""ArticleId"" = a.""Id"" AND s.""Entite"" = 'APT';");

            migrationBuilder.DropColumn(
                name: "PrixVente",
                schema: "negoce",
                table: "situations_stock");
        }
    }
}
