using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ActivitesProjets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Activite",
                schema: "projets",
                table: "projets",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "post_tension");

            migrationBuilder.CreateTable(
                name: "activites",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Libelle = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_activites", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "etapes_activite",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActiviteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false),
                    Libelle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Nature = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Fonctions = table.Column<List<string>>(type: "text[]", nullable: false),
                    DocumentExige = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_etapes_activite", x => x.Id);
                    table.ForeignKey(
                        name: "FK_etapes_activite_activites_ActiviteId",
                        column: x => x.ActiviteId,
                        principalSchema: "projets",
                        principalTable: "activites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_projets_Activite",
                schema: "projets",
                table: "projets",
                column: "Activite");

            migrationBuilder.CreateIndex(
                name: "IX_activites_Code",
                schema: "projets",
                table: "activites",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_etapes_activite_ActiviteId",
                schema: "projets",
                table: "etapes_activite",
                column: "ActiviteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "etapes_activite",
                schema: "projets");

            migrationBuilder.DropTable(
                name: "activites",
                schema: "projets");

            migrationBuilder.DropIndex(
                name: "IX_projets_Activite",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "Activite",
                schema: "projets",
                table: "projets");
        }
    }
}
