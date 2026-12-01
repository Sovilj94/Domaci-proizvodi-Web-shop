using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EPiljara.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OstaciRobe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OstaciRobe",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Godina = table.Column<int>(type: "integer", nullable: false),
                    Sedmica = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Naziv = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Jedinica = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Kolicina = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    UpisanoAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Otpisano = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    ProvjerenoAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OstaciRobe", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OstaciRobe_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OstaciRobe_Godina_Sedmica_ProductId",
                table: "OstaciRobe",
                columns: new[] { "Godina", "Sedmica", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OstaciRobe_ProductId",
                table: "OstaciRobe",
                column: "ProductId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OstaciRobe");
        }
    }
}
