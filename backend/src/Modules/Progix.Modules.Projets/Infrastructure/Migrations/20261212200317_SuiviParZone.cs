using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SuiviParZone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "etapes_zone",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    EtapeActiviteId = table.Column<Guid>(type: "uuid", nullable: false),
                    FaitPar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    FaitLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Remarque = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_etapes_zone", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_etapes_zone_DalleId_EtapeActiviteId",
                schema: "projets",
                table: "etapes_zone",
                columns: new[] { "DalleId", "EtapeActiviteId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "etapes_zone",
                schema: "projets");
        }
    }
}
