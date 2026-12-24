using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <summary>
    /// Remise par dalle (décidée le 2026-12-24). La remise unique de chaque devis est reportée sur ses lignes, quel que soit son état : le prix net
    /// de chaque dalle reste celui déjà utilisé par les factures, les bons et les paiements. Les devis qui ne sont pas en brouillon gardent leurs montants
    /// et leur présentation (indicateur de l'ancien calcul) ; les brouillons remisés passent au nouveau calcul, somme des montants nets par dalle.
    /// Une remise en pourcentage ou d'un montant devient la remise au m² qui donne le prix net facturé jusqu'ici. Les devis à prix libre ne changent pas.
    /// </summary>
    public partial class RemiseParDalle : Migration
    {
        /// <summary>Report sur les lignes ; une dalle encore sans prix garde la remise entière, une remise au-dessus du prix y est ramenée (prix net 0, comme avant).</summary>
        public const string Report = """
            UPDATE devis.lignes l SET "RemiseM2" = CASE
                WHEN d."RemiseType" <> 'm2' THEN CASE WHEN d."TotalHT" > 0 THEN l."PrixM2" - round(l."PrixM2" * d."NetHT" / d."TotalHT", 2) ELSE 0 END
                WHEN l."PrixM2" > 0 THEN LEAST(d."RemiseM2", l."PrixM2") ELSE d."RemiseM2" END
            FROM devis.devis d WHERE d."Id" = l."DevisId" AND NOT d."PrixLibre" AND (d."RemiseM2" > 0 OR d."RemiseValeur" > 0);
            UPDATE devis.devis SET "AncienCalcul" = true WHERE "Etat" <> 'brouillon';
            """;

        /// <summary>
        /// Brouillons remisés : total hors taxe égal à la somme des montants nets, arrondis au centime comme dans l'application
        /// (un demi-centime exact va au centime pair, alors que round() de PostgreSQL l'arrondit vers le haut).
        /// </summary>
        public const string Brouillons = """
            INSERT INTO devis.evenements ("Id", "DevisId", "Quoi", "Qui", "CreatedAt")
            SELECT gen_random_uuid(), d."Id", 'Remise de ' || replace((CASE WHEN d."RemiseType" = 'm2' THEN d."RemiseM2" ELSE d."RemiseValeur" END)::text, '.', ',')
                || CASE d."RemiseType" WHEN 'pourcentage' THEN ' %' WHEN 'montant' THEN ' DH' ELSE ' DH/m²' END || ' reportée sur chaque dalle : elle s''applique désormais au prix unitaire', 'PROGIX', now()
            FROM devis.devis d WHERE d."Etat" = 'brouillon' AND NOT d."PrixLibre" AND (d."RemiseM2" > 0 OR d."RemiseValeur" > 0);
            WITH montants AS (
                SELECT l."DevisId", GREATEST(0, l."PrixM2" - l."RemiseM2") * l."Surface" AS x FROM devis.lignes l),
            nets AS (
                SELECT "DevisId", SUM(round(x, 2) - CASE WHEN mod(x * 10000, 200) = 50 THEN 0.01 ELSE 0 END) AS net FROM montants GROUP BY "DevisId")
            UPDATE devis.devis d SET "NetHT" = n.net, "RemiseTotale" = d."TotalHT" - n.net,
                "Tva" = CASE WHEN d."ExonereTva" THEN 0 ELSE round(n.net * 0.20, 2) END,
                "TotalTTC" = n.net + CASE WHEN d."ExonereTva" THEN 0 ELSE round(n.net * 0.20, 2) END
            FROM nets n WHERE n."DevisId" = d."Id" AND d."Etat" = 'brouillon' AND NOT d."PrixLibre" AND (d."RemiseM2" > 0 OR d."RemiseValeur" > 0);
            UPDATE devis.devis SET "RemiseType" = 'm2', "RemiseM2" = 0, "RemiseValeur" = 0 WHERE "Etat" = 'brouillon' AND NOT "PrixLibre";
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "RemiseM2",
                schema: "devis",
                table: "lignes",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "AncienCalcul",
                schema: "devis",
                table: "devis",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(Report);
            migrationBuilder.Sql(Brouillons);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Retour à une remise unique : la plus forte des dalles du brouillon, à revoir s'il en portait plusieurs ; les totaux suivent au prochain enregistrement.
            migrationBuilder.Sql("""
                UPDATE devis.devis d SET "RemiseM2" = COALESCE((SELECT MAX(l."RemiseM2") FROM devis.lignes l WHERE l."DevisId" = d."Id"), 0) WHERE NOT d."AncienCalcul" AND NOT d."PrixLibre";
                """);
            migrationBuilder.DropColumn(
                name: "RemiseM2",
                schema: "devis",
                table: "lignes");

            migrationBuilder.DropColumn(
                name: "AncienCalcul",
                schema: "devis",
                table: "devis");
        }
    }
}
