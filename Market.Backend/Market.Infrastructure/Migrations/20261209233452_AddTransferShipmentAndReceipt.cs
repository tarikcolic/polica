using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#19): links the stock log to transfers and guards the shipment / receipt columns of StockTransfers.
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddTransferShipmentAndReceipt</c> after StockMovementEntity got its
    /// StockTransferId and the two EF configurations their new rules. No new table; existing rows are valid as they are
    /// (old movements get StockTransferId NULL, and no transfer was shipped before this issue).
    /// <list type="bullet">
    /// <item>StockMovements.StockTransferId: nullable FK to StockTransfers (Restrict), set for TransferOut / TransferIn.</item>
    /// <item>Unique index (StockTransferId, Type), filtered to non-NULL StockTransferId: at most one TransferOut and one
    /// TransferIn per transfer.</item>
    /// <item>CHECK CK_StockTransfers_Shipment: ShippedAt, ShippedById and UnitCostSnapshot all NULL or all set.</item>
    /// <item>CHECK CK_StockTransfers_Receipt: ReceivedAt and ReceivedById both NULL or both set, and only after ShippedAt.</item>
    /// </list>
    /// Applied at API startup (DatabaseInitializer → MigrateAsync).
    /// </remarks>
    public partial class AddTransferShipmentAndReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StockTransferId",
                table: "StockMovements",
                type: "int",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransfers_Receipt",
                table: "StockTransfers",
                sql: "([ReceivedAt] IS NULL AND [ReceivedById] IS NULL) OR ([ReceivedAt] IS NOT NULL AND [ReceivedById] IS NOT NULL AND [ShippedAt] IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransfers_Shipment",
                table: "StockTransfers",
                sql: "([ShippedAt] IS NULL AND [ShippedById] IS NULL AND [UnitCostSnapshot] IS NULL) OR ([ShippedAt] IS NOT NULL AND [ShippedById] IS NOT NULL AND [UnitCostSnapshot] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_StockTransferId_Type",
                table: "StockMovements",
                columns: new[] { "StockTransferId", "Type" },
                unique: true,
                filter: "[StockTransferId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_StockMovements_StockTransfers_StockTransferId",
                table: "StockMovements",
                column: "StockTransferId",
                principalTable: "StockTransfers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockMovements_StockTransfers_StockTransferId",
                table: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransfers_Receipt",
                table: "StockTransfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransfers_Shipment",
                table: "StockTransfers");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_StockTransferId_Type",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "StockTransferId",
                table: "StockMovements");
        }
    }
}
