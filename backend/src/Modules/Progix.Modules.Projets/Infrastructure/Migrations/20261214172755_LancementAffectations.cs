using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LancementAffectations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "Lancement",
                schema: "projets",
                table: "affectations_execution",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "Lancement",
                schema: "projets",
                table: "affectations_etude",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "Lancement",
                schema: "projets",
                table: "affectations",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            // Date de lancement (décidée le 2026-12-14) : les affectations existantes reçoivent leur date d'affectation.
            migrationBuilder.Sql("""
                UPDATE projets.affectations SET "Lancement" = "Debut";
                UPDATE projets.affectations_etude SET "Lancement" = "Debut";
                UPDATE projets.affectations_execution SET "Lancement" = "Debut";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Lancement",
                schema: "projets",
                table: "affectations_execution");

            migrationBuilder.DropColumn(
                name: "Lancement",
                schema: "projets",
                table: "affectations_etude");

            migrationBuilder.DropColumn(
                name: "Lancement",
                schema: "projets",
                table: "affectations");
        }
    }
}
