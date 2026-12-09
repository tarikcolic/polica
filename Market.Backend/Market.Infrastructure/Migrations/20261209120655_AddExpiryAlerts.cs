using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#16): creates the ExpiryAlerts table filled by the expiry alert job.
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddExpiryAlerts</c> after the entity, its EF configuration and the
    /// DbSet were added.
    /// <list type="bullet">
    /// <item>Unique (StockItemId, Level): one alert per stock item and level, which makes the job idempotent.</item>
    /// <item>CHECK: AcknowledgedAt and AcknowledgedById are both NULL or both set.</item>
    /// <item>Index (AcknowledgedAt, Resolution) for the header badge count ("unacknowledged and open").</item>
    /// <item>Foreign keys to StockItems and Users, both Restrict (an alert is history).</item>
    /// </list>
    /// </remarks>
    public partial class AddExpiryAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExpiryAlerts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockItemId = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AcknowledgedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcknowledgedById = table.Column<int>(type: "int", nullable: true),
                    Resolution = table.Column<int>(type: "int", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpiryAlerts", x => x.Id);
                    table.CheckConstraint("CK_ExpiryAlerts_Acknowledged", "([AcknowledgedAt] IS NULL AND [AcknowledgedById] IS NULL) OR ([AcknowledgedAt] IS NOT NULL AND [AcknowledgedById] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ExpiryAlerts_StockItems_StockItemId",
                        column: x => x.StockItemId,
                        principalTable: "StockItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpiryAlerts_Users_AcknowledgedById",
                        column: x => x.AcknowledgedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExpiryAlerts_AcknowledgedAt_Resolution",
                table: "ExpiryAlerts",
                columns: new[] { "AcknowledgedAt", "Resolution" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpiryAlerts_AcknowledgedById",
                table: "ExpiryAlerts",
                column: "AcknowledgedById");

            migrationBuilder.CreateIndex(
                name: "IX_ExpiryAlerts_StockItemId_Level",
                table: "ExpiryAlerts",
                columns: new[] { "StockItemId", "Level" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExpiryAlerts");
        }
    }
}
