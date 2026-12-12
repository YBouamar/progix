using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EssaisLaboratoire : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "essais_lot",
                schema: "negoce",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeclarationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeEssaiId = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeNom = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Unite = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Minimum = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: true),
                    Maximum = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: true),
                    DateEssai = table.Column<DateOnly>(type: "date", nullable: false),
                    AgeJours = table.Column<int>(type: "integer", nullable: false),
                    Valeur = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: true),
                    Conforme = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Par = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Annule = table.Column<bool>(type: "boolean", nullable: false),
                    MotifAnnulation = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AnnulePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AnnuleLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_essais_lot", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "types_essai",
                schema: "negoce",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nom = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Unite = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    AgeJours = table.Column<int>(type: "integer", nullable: true),
                    Minimum = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: true),
                    Maximum = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: true),
                    CategorieIds = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_types_essai", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_essais_lot_DeclarationId",
                schema: "negoce",
                table: "essais_lot",
                column: "DeclarationId");

            migrationBuilder.CreateIndex(
                name: "IX_types_essai_Nom",
                schema: "negoce",
                table: "types_essai",
                column: "Nom",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "essais_lot",
                schema: "negoce");

            migrationBuilder.DropTable(
                name: "types_essai",
                schema: "negoce");
        }
    }
}
