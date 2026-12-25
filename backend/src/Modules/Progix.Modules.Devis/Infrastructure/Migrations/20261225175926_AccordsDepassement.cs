using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AccordsDepassement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "accords_depassement",
                schema: "devis",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjetId = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    MontantDevis = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    MontantPreExecution = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ValideParId = table.Column<Guid>(type: "uuid", nullable: false),
                    ValidePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Commentaire = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accords_depassement", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_accords_depassement_CreatedAt",
                schema: "devis",
                table: "accords_depassement",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_accords_depassement_ProjetId_DalleId",
                schema: "devis",
                table: "accords_depassement",
                columns: new[] { "ProjetId", "DalleId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "accords_depassement",
                schema: "devis");
        }
    }
}
