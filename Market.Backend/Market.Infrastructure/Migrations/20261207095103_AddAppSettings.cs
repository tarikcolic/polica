using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#11): creates the AppSettings table and inserts its one row with the default values (90, 30, 180, 30).
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddAppSettings</c> after AppSettingsEntity, its EF configuration
    /// (with HasData) and the DbSet were added.
    /// <list type="bullet">
    /// <item>Id is a plain int (no IDENTITY): the row always has Id = 1.</item>
    /// <item>CK_AppSettings_SingleRow ([Id] = 1) together with the primary key: the table can never hold a second
    /// row.</item>
    /// <item>The other CHECK constraints repeat the validator's rules (all values &gt; 0, second threshold &lt; first,
    /// upper limits) as the last guard.</item>
    /// <item>InsertData: the default row, in every environment, so the settings exist before anyone opens the page.</item>
    /// </list>
    /// </remarks>
    public partial class AddAppSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    ExpiryAlertFirstThresholdDays = table.Column<int>(type: "int", nullable: false),
                    ExpiryAlertSecondThresholdDays = table.Column<int>(type: "int", nullable: false),
                    MinShelfLifeOnReceiptDays = table.Column<int>(type: "int", nullable: false),
                    TransferSuggestionLookbackDays = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppSettings", x => x.Id);
                    table.CheckConstraint("CK_AppSettings_ExpiryAlertThresholds", "[ExpiryAlertSecondThresholdDays] > 0 AND [ExpiryAlertSecondThresholdDays] < [ExpiryAlertFirstThresholdDays] AND [ExpiryAlertFirstThresholdDays] <= 365");
                    table.CheckConstraint("CK_AppSettings_MinShelfLifeOnReceiptDays", "[MinShelfLifeOnReceiptDays] > 0 AND [MinShelfLifeOnReceiptDays] <= 1825");
                    table.CheckConstraint("CK_AppSettings_SingleRow", "[Id] = 1");
                    table.CheckConstraint("CK_AppSettings_TransferSuggestionLookbackDays", "[TransferSuggestionLookbackDays] > 0 AND [TransferSuggestionLookbackDays] <= 365");
                });

            migrationBuilder.InsertData(
                table: "AppSettings",
                columns: new[] { "Id", "ExpiryAlertFirstThresholdDays", "ExpiryAlertSecondThresholdDays", "MinShelfLifeOnReceiptDays", "TransferSuggestionLookbackDays" },
                values: new object[] { 1, 90, 30, 180, 30 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppSettings");
        }
    }
}
