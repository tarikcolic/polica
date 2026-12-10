using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#20): creates the WriteOffs table (write-offs with the manager's approval) and links the stock log to it.
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddWriteOffs</c> after the entity, its EF configuration, the DbSet and
    /// StockMovementEntity.WriteOffId were added. Existing rows stay valid (old movements get WriteOffId NULL).
    /// <list type="bullet">
    /// <item>CHECK: Quantity &gt; 0; ApprovedAt and ApprovedById both NULL or both set; a rejected write-off (Status 3)
    /// has its RejectionNote; UnitCostSnapshot is set exactly for the approved ones (Status 2).</item>
    /// <item>RowVersion (rowversion): optimistic concurrency when the same write-off is decided twice at once.</item>
    /// <item>Indexes (StockItemId, Status) for the "already in pending proposals" sum and (Status, ApprovedAt) for the
    /// loss report.</item>
    /// <item>Foreign keys to StockItems, WriteOffReasons and twice to Users, all Restrict (a loss is history).</item>
    /// <item>StockMovements.WriteOffId: nullable FK, unique (filtered to non-NULL): one movement per approved write-off.</item>
    /// </list>
    /// Applied at API startup (DatabaseInitializer → MigrateAsync).
    /// </remarks>
    public partial class AddWriteOffs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WriteOffId",
                table: "StockMovements",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WriteOffs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockItemId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    WriteOffReasonId = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    UnitCostSnapshot = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RequestedById = table.Column<int>(type: "int", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedById = table.Column<int>(type: "int", nullable: true),
                    RejectionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WriteOffs", x => x.Id);
                    table.CheckConstraint("CK_WriteOffs_Decision", "([ApprovedAt] IS NULL AND [ApprovedById] IS NULL) OR ([ApprovedAt] IS NOT NULL AND [ApprovedById] IS NOT NULL)");
                    table.CheckConstraint("CK_WriteOffs_Quantity", "[Quantity] > 0");
                    table.CheckConstraint("CK_WriteOffs_RejectionNote", "[Status] <> 3 OR [RejectionNote] IS NOT NULL");
                    table.CheckConstraint("CK_WriteOffs_UnitCostSnapshot", "([Status] = 2 AND [UnitCostSnapshot] IS NOT NULL) OR ([Status] <> 2 AND [UnitCostSnapshot] IS NULL)");
                    table.ForeignKey(
                        name: "FK_WriteOffs_StockItems_StockItemId",
                        column: x => x.StockItemId,
                        principalTable: "StockItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WriteOffs_Users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WriteOffs_Users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WriteOffs_WriteOffReasons_WriteOffReasonId",
                        column: x => x.WriteOffReasonId,
                        principalTable: "WriteOffReasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_WriteOffId",
                table: "StockMovements",
                column: "WriteOffId",
                unique: true,
                filter: "[WriteOffId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WriteOffs_ApprovedById",
                table: "WriteOffs",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_WriteOffs_RequestedById",
                table: "WriteOffs",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_WriteOffs_Status_ApprovedAt",
                table: "WriteOffs",
                columns: new[] { "Status", "ApprovedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WriteOffs_StockItemId_Status",
                table: "WriteOffs",
                columns: new[] { "StockItemId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WriteOffs_WriteOffReasonId",
                table: "WriteOffs",
                column: "WriteOffReasonId");

            migrationBuilder.AddForeignKey(
                name: "FK_StockMovements_WriteOffs_WriteOffId",
                table: "StockMovements",
                column: "WriteOffId",
                principalTable: "WriteOffs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockMovements_WriteOffs_WriteOffId",
                table: "StockMovements");

            migrationBuilder.DropTable(
                name: "WriteOffs");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_WriteOffId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "WriteOffId",
                table: "StockMovements");
        }
    }
}
