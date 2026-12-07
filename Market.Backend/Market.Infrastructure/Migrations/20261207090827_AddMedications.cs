using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Market.Infrastructure.Migrations
{
    /// <summary>
    /// Polica (#10): creates the Medications table, the catalog (counted entity).
    /// </summary>
    /// <remarks>
    /// Generated with <c>dotnet ef migrations add AddMedications</c> after MedicationEntity, its EF configuration and
    /// the DbSet were added.
    /// <list type="bullet">
    /// <item>CK_Medications_PackSize / CK_Medications_MinStockLevel: CHECK constraints, PackSize &gt; 0 and
    /// MinStockLevel &gt;= 0, also when a value bypasses the validators.</item>
    /// <item>FK to Manufacturers and DosageForms (code lists from #6), Restrict.</item>
    /// <item>IX_Medications_Name_Strength_PackSize_ManufacturerId: filtered unique index, the business key of a
    /// medication; the last guard behind the duplicate check in the handlers.</item>
    /// <item>IX_Medications_Name and IX_Medications_AtcCode: for the catalog search (name contains, ATC starts with)
    /// and sorting.</item>
    /// </list>
    /// No rows are inserted here: demo medications come from DynamicDataSeeder.
    /// </remarks>
    public partial class AddMedications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Medications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AtcCode = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    Strength = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PackSize = table.Column<int>(type: "int", nullable: false),
                    IsPrescriptionOnly = table.Column<bool>(type: "bit", nullable: false),
                    MinStockLevel = table.Column<int>(type: "int", nullable: false),
                    ManufacturerId = table.Column<int>(type: "int", nullable: false),
                    DosageFormId = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Medications", x => x.Id);
                    table.CheckConstraint("CK_Medications_MinStockLevel", "[MinStockLevel] >= 0");
                    table.CheckConstraint("CK_Medications_PackSize", "[PackSize] > 0");
                    table.ForeignKey(
                        name: "FK_Medications_DosageForms_DosageFormId",
                        column: x => x.DosageFormId,
                        principalTable: "DosageForms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Medications_Manufacturers_ManufacturerId",
                        column: x => x.ManufacturerId,
                        principalTable: "Manufacturers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Medications_AtcCode",
                table: "Medications",
                column: "AtcCode");

            migrationBuilder.CreateIndex(
                name: "IX_Medications_DosageFormId",
                table: "Medications",
                column: "DosageFormId");

            migrationBuilder.CreateIndex(
                name: "IX_Medications_ManufacturerId",
                table: "Medications",
                column: "ManufacturerId");

            migrationBuilder.CreateIndex(
                name: "IX_Medications_Name",
                table: "Medications",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Medications_Name_Strength_PackSize_ManufacturerId",
                table: "Medications",
                columns: new[] { "Name", "Strength", "PackSize", "ManufacturerId" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Medications");
        }
    }
}
