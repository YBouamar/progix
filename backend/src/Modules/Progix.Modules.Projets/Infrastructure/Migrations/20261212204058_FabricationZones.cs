using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FabricationZones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<Guid>>(
                name: "ArticleIds",
                schema: "projets",
                table: "activites",
                type: "uuid[]",
                nullable: false,
                // Activités existantes : aucun article lié au départ.
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.CreateTable(
                name: "besoins_zone",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArticleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Designation = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Unite = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Quantite = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_besoins_zone", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lots_zone",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    LotId = table.Column<Guid>(type: "uuid", nullable: false),
                    NumeroLot = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ArticleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Designation = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Unite = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Quantite = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    Par = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lots_zone", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_besoins_zone_DalleId_ArticleId",
                schema: "projets",
                table: "besoins_zone",
                columns: new[] { "DalleId", "ArticleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lots_zone_DalleId",
                schema: "projets",
                table: "lots_zone",
                column: "DalleId");

            migrationBuilder.CreateIndex(
                name: "IX_lots_zone_LotId",
                schema: "projets",
                table: "lots_zone",
                column: "LotId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "besoins_zone",
                schema: "projets");

            migrationBuilder.DropTable(
                name: "lots_zone",
                schema: "projets");

            migrationBuilder.DropColumn(
                name: "ArticleIds",
                schema: "projets",
                table: "activites");
        }
    }
}
