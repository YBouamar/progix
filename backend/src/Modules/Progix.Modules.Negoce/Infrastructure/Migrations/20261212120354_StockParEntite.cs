using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StockParEntite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {



            migrationBuilder.AddColumn<string>(
                name: "Entite",
                schema: "negoce",
                table: "mouvements",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "situations_stock",
                schema: "negoce",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ArticleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CoutMoyen = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    SeuilAlerte = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    VersionStock = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_situations_stock", x => x.Id);
                    table.ForeignKey(
                        name: "FK_situations_stock_articles_ArticleId",
                        column: x => x.ArticleId,
                        principalSchema: "negoce",
                        principalTable: "articles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mouvements_Entite_ArticleId",
                schema: "negoce",
                table: "mouvements",
                columns: new[] { "Entite", "ArticleId" });

            migrationBuilder.CreateIndex(
                name: "IX_situations_stock_ArticleId_Entite",
                schema: "negoce",
                table: "situations_stock",
                columns: new[] { "ArticleId", "Entite" },
                unique: true);

            // Chaque mouvement prend l'entité de sa pièce (réception d'achat, bon de livraison) ; un mouvement saisi sans pièce va à Africa PT.
            migrationBuilder.Sql(@"
UPDATE negoce.mouvements m SET ""Entite"" = c.""Entite""
FROM negoce.receptions r JOIN negoce.commandes_achat c ON c.""Id"" = r.""CommandeId""
WHERE m.""PieceType"" = 'reception' AND m.""PieceId"" = r.""Id"";
UPDATE negoce.mouvements m SET ""Entite"" = d.""Entite""
FROM negoce.documents_vente d
WHERE m.""PieceType"" = 'bl' AND m.""PieceId"" = d.""Id"";
UPDATE negoce.mouvements SET ""Entite"" = 'APT' WHERE ""Entite"" = '';");

            // Reprise : chaque article reçoit une situation par entité avec le coût moyen qu'il portait (catalogue commun).
            // Le seuil d'alerte ne va qu'aux entités qui ont déjà tenu l'article : ailleurs il donnerait une alerte sans objet.
            migrationBuilder.Sql(@"
INSERT INTO negoce.situations_stock (""Id"", ""ArticleId"", ""Entite"", ""CoutMoyen"", ""SeuilAlerte"", ""VersionStock"", ""CreatedAt"")
SELECT gen_random_uuid(), a.""Id"", e.code, a.""CoutMoyen"",
       CASE WHEN EXISTS (SELECT 1 FROM negoce.mouvements m WHERE m.""ArticleId"" = a.""Id"" AND m.""Entite"" = e.code) THEN a.""SeuilAlerte"" ELSE 0 END,
       0, now()
FROM negoce.articles a CROSS JOIN (VALUES ('APT'), ('BBR')) AS e(code);");

            migrationBuilder.DropColumn(
                name: "CoutMoyen",
                schema: "negoce",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "SeuilAlerte",
                schema: "negoce",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "VersionStock",
                schema: "negoce",
                table: "articles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "situations_stock",
                schema: "negoce");

            migrationBuilder.DropIndex(
                name: "IX_mouvements_Entite_ArticleId",
                schema: "negoce",
                table: "mouvements");

            migrationBuilder.DropColumn(
                name: "Entite",
                schema: "negoce",
                table: "mouvements");

            migrationBuilder.AddColumn<decimal>(
                name: "CoutMoyen",
                schema: "negoce",
                table: "articles",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SeuilAlerte",
                schema: "negoce",
                table: "articles",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "VersionStock",
                schema: "negoce",
                table: "articles",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
