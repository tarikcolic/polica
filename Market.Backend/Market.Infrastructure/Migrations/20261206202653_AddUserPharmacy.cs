using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#8): employees = the starter's Users table extended with PharmacyId (no new Employee table).
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddUserPharmacy</c> after MarketUserEntity got PharmacyId and
    /// UserEntityConfiguration the FK and the two indexes.
    /// <list type="bullet">
    /// <item>PharmacyId is nullable: the administrator has no pharmacy, and the users that already exist get NULL.
    /// DynamicDataSeeder then assigns the demo manager and pharmacists to AP-01.</item>
    /// <item>IX_Users_PharmacyId: plain index for the FK (all users of one pharmacy).</item>
    /// <item>IX_Users_PharmacyId_OneActiveManager: filtered UNIQUE index, at most one enabled, not deleted manager
    /// per pharmacy; the last guard behind the same check in the employee handlers.</item>
    /// <item>FK_Users_Pharmacies_PharmacyId, Restrict: a pharmacy that still has employees cannot be deleted.</item>
    /// </list>
    /// Down() removes the FK and the indexes before the column they are built on.
    /// </remarks>
    public partial class AddUserPharmacy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PharmacyId",
                table: "Users",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_PharmacyId",
                table: "Users",
                column: "PharmacyId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_PharmacyId_OneActiveManager",
                table: "Users",
                column: "PharmacyId",
                unique: true,
                filter: "[IsManager] = 1 AND [IsEnabled] = 1 AND [IsDeleted] = 0 AND [PharmacyId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Users_Pharmacies_PharmacyId",
                table: "Users",
                column: "PharmacyId",
                principalTable: "Pharmacies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Users_Pharmacies_PharmacyId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_PharmacyId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_PharmacyId_OneActiveManager",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PharmacyId",
                table: "Users");
        }
    }
}
