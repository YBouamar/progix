using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlanningDemandesDevis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "AnnulationMotif",
                schema: "projets",
                table: "demandes_planning",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DemandeDevisCode",
                schema: "projets",
                table: "demandes_planning",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DemandeDevisId",
                schema: "projets",
                table: "demandes_planning",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_demandes_planning_DemandeDevisId",
                schema: "projets",
                table: "demandes_planning",
                column: "DemandeDevisId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_demandes_planning_DemandeDevisId",
                schema: "projets",
                table: "demandes_planning");

            migrationBuilder.DropColumn(
                name: "DemandeDevisCode",
                schema: "projets",
                table: "demandes_planning");

            migrationBuilder.DropColumn(
                name: "DemandeDevisId",
                schema: "projets",
                table: "demandes_planning");

            migrationBuilder.AlterColumn<string>(
                name: "AnnulationMotif",
                schema: "projets",
                table: "demandes_planning",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);
        }
    }
}
