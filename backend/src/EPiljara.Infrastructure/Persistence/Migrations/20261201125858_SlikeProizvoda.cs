using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EPiljara.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SlikeProizvoda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ArhiviranaAt",
                table: "Slike",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProductId",
                table: "Slike",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Slike_ProductId",
                table: "Slike",
                column: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_Slike_Products_ProductId",
                table: "Slike",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Postojeće slike se vežu za proizvod koji ih koristi (fotografija ili izrez). Živ proizvod
            // ima prednost pred obrisanim; slika obrisanog proizvoda odmah ide u istoriju. Slika koju
            // dijeli više proizvoda ide najranije napravljenom — ostali je i dalje koriste po URL-u.
            migrationBuilder.Sql("""
                UPDATE "Slike" s
                SET "ProductId" = v."Id",
                    "ArhiviranaAt" = CASE WHEN v."IsDeleted" THEN v."UpdatedAt" END
                FROM (
                    SELECT DISTINCT ON (u."Url") u."Url", p."Id", p."IsDeleted", p."UpdatedAt"
                    FROM "Products" p
                    CROSS JOIN LATERAL (VALUES (p."ImageUrl"), (p."IzrezUrl")) AS u("Url")
                    WHERE u."Url" LIKE '/slike/%'
                    ORDER BY u."Url", p."IsDeleted", p."CreatedAt"
                ) v
                WHERE '/slike/' || s."Kljuc" = v."Url";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Slike_Products_ProductId",
                table: "Slike");

            migrationBuilder.DropIndex(
                name: "IX_Slike_ProductId",
                table: "Slike");

            migrationBuilder.DropColumn(
                name: "ArhiviranaAt",
                table: "Slike");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "Slike");
        }
    }
}
