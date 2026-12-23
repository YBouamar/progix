using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Partenaires.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InformationsClient : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AVerifier",
                schema: "partenaires",
                table: "partenaires",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Provenance",
                schema: "partenaires",
                table: "partenaires",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VerifieLe",
                schema: "partenaires",
                table: "partenaires",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerifiePar",
                schema: "partenaires",
                table: "partenaires",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "demandes_informations",
                schema: "partenaires",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Empreinte = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Repere = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PartenaireId = table.Column<Guid>(type: "uuid", nullable: true),
                    Etat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExpireLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreeParId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RempliLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnnuleLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnnulePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demandes_informations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_demandes_informations_partenaires_PartenaireId",
                        column: x => x.PartenaireId,
                        principalSchema: "partenaires",
                        principalTable: "partenaires",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "receptions_informations",
                schema: "partenaires",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DemandeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Etat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Contenu = table.Column<string>(type: "jsonb", nullable: true),
                    Propositions = table.Column<string>(type: "jsonb", nullable: false),
                    Fiches = table.Column<string>(type: "jsonb", nullable: false),
                    TraiteeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TraiteePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receptions_informations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_receptions_informations_demandes_informations_DemandeId",
                        column: x => x.DemandeId,
                        principalSchema: "partenaires",
                        principalTable: "demandes_informations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_partenaires_AVerifier",
                schema: "partenaires",
                table: "partenaires",
                column: "AVerifier",
                filter: "\"AVerifier\"");

            migrationBuilder.CreateIndex(
                name: "IX_demandes_informations_Empreinte",
                schema: "partenaires",
                table: "demandes_informations",
                column: "Empreinte",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_demandes_informations_PartenaireId",
                schema: "partenaires",
                table: "demandes_informations",
                column: "PartenaireId");

            migrationBuilder.CreateIndex(
                name: "IX_receptions_informations_DemandeId",
                schema: "partenaires",
                table: "receptions_informations",
                column: "DemandeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receptions_informations_Etat",
                schema: "partenaires",
                table: "receptions_informations",
                column: "Etat");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "receptions_informations",
                schema: "partenaires");

            migrationBuilder.DropTable(
                name: "demandes_informations",
                schema: "partenaires");

            migrationBuilder.DropIndex(
                name: "IX_partenaires_AVerifier",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "AVerifier",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "Provenance",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "VerifieLe",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "VerifiePar",
                schema: "partenaires",
                table: "partenaires");
        }
    }
}
