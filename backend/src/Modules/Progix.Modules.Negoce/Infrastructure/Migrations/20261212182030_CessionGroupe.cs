using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CessionGroupe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Annule",
                schema: "negoce",
                table: "receptions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "AnnuleLe",
                schema: "negoce",
                table: "receptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnnulePar",
                schema: "negoce",
                table: "receptions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CessionLivraisonId",
                schema: "negoce",
                table: "receptions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CessionLivraisonNumero",
                schema: "negoce",
                table: "receptions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotifAnnulation",
                schema: "negoce",
                table: "receptions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CessionLigneId",
                schema: "negoce",
                table: "lignes_achat",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CessionCommandeId",
                schema: "negoce",
                table: "commandes_achat",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CessionCommandeNumero",
                schema: "negoce",
                table: "commandes_achat",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_receptions_CessionLivraisonId",
                schema: "negoce",
                table: "receptions",
                column: "CessionLivraisonId");

            migrationBuilder.CreateIndex(
                name: "IX_commandes_achat_CessionCommandeId",
                schema: "negoce",
                table: "commandes_achat",
                column: "CessionCommandeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_receptions_CessionLivraisonId",
                schema: "negoce",
                table: "receptions");

            migrationBuilder.DropIndex(
                name: "IX_commandes_achat_CessionCommandeId",
                schema: "negoce",
                table: "commandes_achat");

            migrationBuilder.DropColumn(
                name: "Annule",
                schema: "negoce",
                table: "receptions");

            migrationBuilder.DropColumn(
                name: "AnnuleLe",
                schema: "negoce",
                table: "receptions");

            migrationBuilder.DropColumn(
                name: "AnnulePar",
                schema: "negoce",
                table: "receptions");

            migrationBuilder.DropColumn(
                name: "CessionLivraisonId",
                schema: "negoce",
                table: "receptions");

            migrationBuilder.DropColumn(
                name: "CessionLivraisonNumero",
                schema: "negoce",
                table: "receptions");

            migrationBuilder.DropColumn(
                name: "MotifAnnulation",
                schema: "negoce",
                table: "receptions");

            migrationBuilder.DropColumn(
                name: "CessionLigneId",
                schema: "negoce",
                table: "lignes_achat");

            migrationBuilder.DropColumn(
                name: "CessionCommandeId",
                schema: "negoce",
                table: "commandes_achat");

            migrationBuilder.DropColumn(
                name: "CessionCommandeNumero",
                schema: "negoce",
                table: "commandes_achat");
        }
    }
}
