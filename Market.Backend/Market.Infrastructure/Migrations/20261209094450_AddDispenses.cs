using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#15): creates the dispensing tables and links the stock log to them.
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddDispenses</c> after the two entities, their EF configurations, the
    /// DbSets and the sequence were added.
    /// <list type="bullet">
    /// <item>SEQUENCE DispenseNumbers: the counting part of "DSP-2026-00017" (DispenseNumberGenerator).</item>
    /// <item>Dispenses: unique Number; CHECK "[Type] &lt;&gt; 1 OR [PrescriptionNumber] IS NOT NULL" (a prescription
    /// needs its number); index (PharmacyId, DispensedAt) for the history and #17.</item>
    /// <item>DispenseItems: one row per batch used; CHECK Quantity &gt; 0; UnitCostSnapshot decimal(18,4); FK to
    /// Dispenses Cascade (the rows are part of the document), FK to StockItems Restrict.</item>
    /// <item>StockMovements: new nullable FK DispenseItemId (Restrict), set for Type = Dispense. Existing rows (receipts)
    /// get NULL.</item>
    /// </list>
    /// </remarks>
    public partial class AddDispenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence<int>(
                name: "DispenseNumbers");

            migrationBuilder.AddColumn<int>(
                name: "DispenseItemId",
                table: "StockMovements",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Dispenses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    PrescriptionNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DispensedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PharmacyId = table.Column<int>(type: "int", nullable: false),
                    PharmacistId = table.Column<int>(type: "int", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Dispenses", x => x.Id);
                    table.CheckConstraint("CK_Dispenses_PrescriptionNumber", "[Type] <> 1 OR [PrescriptionNumber] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_Dispenses_Pharmacies_PharmacyId",
                        column: x => x.PharmacyId,
                        principalTable: "Pharmacies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Dispenses_Users_PharmacistId",
                        column: x => x.PharmacistId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DispenseItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DispenseId = table.Column<int>(type: "int", nullable: false),
                    StockItemId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitCostSnapshot = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispenseItems", x => x.Id);
                    table.CheckConstraint("CK_DispenseItems_Quantity", "[Quantity] > 0");
                    table.ForeignKey(
                        name: "FK_DispenseItems_Dispenses_DispenseId",
                        column: x => x.DispenseId,
                        principalTable: "Dispenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DispenseItems_StockItems_StockItemId",
                        column: x => x.StockItemId,
                        principalTable: "StockItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_DispenseItemId",
                table: "StockMovements",
                column: "DispenseItemId");

            migrationBuilder.CreateIndex(
                name: "IX_DispenseItems_DispenseId",
                table: "DispenseItems",
                column: "DispenseId");

            migrationBuilder.CreateIndex(
                name: "IX_DispenseItems_StockItemId",
                table: "DispenseItems",
                column: "StockItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Dispenses_Number",
                table: "Dispenses",
                column: "Number",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Dispenses_PharmacistId",
                table: "Dispenses",
                column: "PharmacistId");

            migrationBuilder.CreateIndex(
                name: "IX_Dispenses_PharmacyId_DispensedAt",
                table: "Dispenses",
                columns: new[] { "PharmacyId", "DispensedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_StockMovements_DispenseItems_DispenseItemId",
                table: "StockMovements",
                column: "DispenseItemId",
                principalTable: "DispenseItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockMovements_DispenseItems_DispenseItemId",
                table: "StockMovements");

            migrationBuilder.DropTable(
                name: "DispenseItems");

            migrationBuilder.DropTable(
                name: "Dispenses");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_DispenseItemId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "DispenseItemId",
                table: "StockMovements");

            migrationBuilder.DropSequence(
                name: "DispenseNumbers");
        }
    }
}
