using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#18): creates the StockTransfers table (transfers of a batch between pharmacies).
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddStockTransfers</c> after the entity, its EF configuration and the
    /// DbSet were added. Only a new table: no existing table or row changes.
    /// <list type="bullet">
    /// <item>CHECK: Quantity &gt; 0; ApprovedAt and ApprovedById both NULL or both set; a rejected transfer (Status 3)
    /// always has its RejectionNote.</item>
    /// <item>RowVersion (rowversion): optimistic concurrency when two managers change the same transfer at once.</item>
    /// <item>Indexes (ToPharmacyId, Status) for the incoming tab and (FromStockItemId, Status) for the outgoing tab and
    /// the "already in open transfers" sum.</item>
    /// <item>Foreign keys to StockItems, Pharmacies and four times to Users, all Restrict (a transfer is history).</item>
    /// <item>ShippedAt/ById, ReceivedAt/ById and UnitCostSnapshot stay NULL until #19 (shipping and receipt).</item>
    /// </list>
    /// </remarks>
    public partial class AddStockTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StockTransfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FromStockItemId = table.Column<int>(type: "int", nullable: false),
                    ToPharmacyId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    UnitCostSnapshot = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RequestedById = table.Column<int>(type: "int", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedById = table.Column<int>(type: "int", nullable: true),
                    RejectionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ShippedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ShippedById = table.Column<int>(type: "int", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReceivedById = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransfers", x => x.Id);
                    table.CheckConstraint("CK_StockTransfers_Decision", "([ApprovedAt] IS NULL AND [ApprovedById] IS NULL) OR ([ApprovedAt] IS NOT NULL AND [ApprovedById] IS NOT NULL)");
                    table.CheckConstraint("CK_StockTransfers_Quantity", "[Quantity] > 0");
                    table.CheckConstraint("CK_StockTransfers_RejectionNote", "[Status] <> 3 OR [RejectionNote] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_StockTransfers_Pharmacies_ToPharmacyId",
                        column: x => x.ToPharmacyId,
                        principalTable: "Pharmacies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_StockItems_FromStockItemId",
                        column: x => x.FromStockItemId,
                        principalTable: "StockItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Users_ReceivedById",
                        column: x => x.ReceivedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Users_ShippedById",
                        column: x => x.ShippedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_ApprovedById",
                table: "StockTransfers",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_FromStockItemId_Status",
                table: "StockTransfers",
                columns: new[] { "FromStockItemId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_ReceivedById",
                table: "StockTransfers",
                column: "ReceivedById");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_RequestedById",
                table: "StockTransfers",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_ShippedById",
                table: "StockTransfers",
                column: "ShippedById");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_ToPharmacyId_Status",
                table: "StockTransfers",
                columns: new[] { "ToPharmacyId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StockTransfers");
        }
    }
}
