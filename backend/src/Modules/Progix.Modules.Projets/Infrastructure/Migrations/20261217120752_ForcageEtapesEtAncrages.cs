using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ForcageEtapesEtAncrages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DemarrageForceLe",
                schema: "projets",
                table: "projets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DemarrageForceMotif",
                schema: "projets",
                table: "projets",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DemarrageForcePar",
                schema: "projets",
                table: "projets",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ForceeLe",
                schema: "projets",
                table: "etapes_zone",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForceePar",
                schema: "projets",
                table: "etapes_zone",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotifForcage",
                schema: "projets",
                table: "etapes_zone",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ForceeLe",
                schema: "projets",
                table: "etapes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForceePar",
                schema: "projets",
                table: "etapes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotifForcage",
                schema: "projets",
                table: "etapes",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Nature",
                schema: "projets",
                table: "etape_traces",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "deverrouillage");

            migrationBuilder.AddColumn<bool>(
                name: "DoublerAncrages",
                schema: "projets",
                table: "dalles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Reprise (décidée le 2026-12-17) : case cochée sur les dalles qui ont une ancienne ligne groupée de commande (2 ancrages par câble),
            // pour ne changer ni les quantités ni les montants déjà émis (voir RepriseDoublementAncrages).
            migrationBuilder.Sql(Progix.Modules.Projets.Infrastructure.RepriseDoublementAncrages.Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DemarrageForceLe",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "DemarrageForceMotif",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "DemarrageForcePar",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "ForceeLe",
                schema: "projets",
                table: "etapes_zone");

            migrationBuilder.DropColumn(
                name: "ForceePar",
                schema: "projets",
                table: "etapes_zone");

            migrationBuilder.DropColumn(
                name: "MotifForcage",
                schema: "projets",
                table: "etapes_zone");

            migrationBuilder.DropColumn(
                name: "ForceeLe",
                schema: "projets",
                table: "etapes");

            migrationBuilder.DropColumn(
                name: "ForceePar",
                schema: "projets",
                table: "etapes");

            migrationBuilder.DropColumn(
                name: "MotifForcage",
                schema: "projets",
                table: "etapes");

            migrationBuilder.DropColumn(
                name: "Nature",
                schema: "projets",
                table: "etape_traces");

            migrationBuilder.DropColumn(
                name: "DoublerAncrages",
                schema: "projets",
                table: "dalles");
        }
    }
}
