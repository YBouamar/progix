using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Messagerie.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "messagerie");

            migrationBuilder.CreateTable(
                name: "conversations",
                schema: "messagerie",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Paire = table.Column<string>(type: "character varying(65)", maxLength: 65, nullable: true),
                    Nom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreateurId = table.Column<Guid>(type: "uuid", nullable: false),
                    CleCreation = table.Column<Guid>(type: "uuid", nullable: false),
                    GerantId = table.Column<Guid>(type: "uuid", nullable: true),
                    DernierNumero = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conversations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "depots",
                schema: "messagerie",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AuteurId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_depots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "messages",
                schema: "messagerie",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<long>(type: "bigint", nullable: false),
                    Evenement = table.Column<bool>(type: "boolean", nullable: false),
                    AuteurId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuteurNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Texte = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Fichiers = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SupprimeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Cle = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_messages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_messages_conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalSchema: "messagerie",
                        principalTable: "conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "participants",
                schema: "messagerie",
                columns: table => new
                {
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ArriveLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DepuisNumero = table.Column<long>(type: "bigint", nullable: false),
                    LuNumero = table.Column<long>(type: "bigint", nullable: false),
                    Sourdine = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_participants", x => new { x.ConversationId, x.UserId });
                    table.ForeignKey(
                        name: "FK_participants_conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalSchema: "messagerie",
                        principalTable: "conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_conversations_CreateurId_CleCreation",
                schema: "messagerie",
                table: "conversations",
                columns: new[] { "CreateurId", "CleCreation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_conversations_Paire",
                schema: "messagerie",
                table: "conversations",
                column: "Paire",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_depots_CreatedAt",
                schema: "messagerie",
                table: "depots",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_messages_AuteurId_Cle",
                schema: "messagerie",
                table: "messages",
                columns: new[] { "AuteurId", "Cle" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_messages_ConversationId_Numero",
                schema: "messagerie",
                table: "messages",
                columns: new[] { "ConversationId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_participants_UserId",
                schema: "messagerie",
                table: "participants",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "depots",
                schema: "messagerie");

            migrationBuilder.DropTable(
                name: "messages",
                schema: "messagerie");

            migrationBuilder.DropTable(
                name: "participants",
                schema: "messagerie");

            migrationBuilder.DropTable(
                name: "conversations",
                schema: "messagerie");
        }
    }
}
