namespace Market.Infrastructure.Database.Configurations.Stock;

/// <summary>
/// Polica (#13): EF Core Fluent API mapping of <see cref="StockItemEntity"/> to the "StockItems" table: the stock of one
/// batch in one pharmacy.
/// </summary>
public sealed class StockItemEntityConfiguration : IEntityTypeConfiguration<StockItemEntity>
{
    public void Configure(EntityTypeBuilder<StockItemEntity> b)
    {
        // Issue #13: CHECK (Quantity >= 0). Even if a handler had a bug, the database refuses negative stock.
        b.ToTable("StockItems", t =>
            t.HasCheckConstraint("CK_StockItems_Quantity", "[Quantity] >= 0"));

        b.HasKey(x => x.Id);

        // decimal(18,4) instead of the project default (18,2): an average of prices is rarely a round number of
        // fening, and 4 places keep the rounding error of repeated averaging small.
        b.Property(x => x.AverageUnitCost)
            .HasPrecision(18, 4);

        b.Property(x => x.ShelfLocation)
            .HasMaxLength(StockItemEntity.Constraints.ShelfLocationMaxLength);

        // SQL Server "rowversion" column: filled and changed by the database on every UPDATE, and used by EF Core as a
        // concurrency token (UPDATE ... WHERE Id = @id AND RowVersion = @original).
        b.Property(x => x.RowVersion)
            .IsRowVersion();

        // Issue #13: unique (PharmacyId, BatchId): one row per pharmacy and batch. It also serves the PharmacyId FK.
        b.HasIndex(x => new { x.PharmacyId, x.BatchId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        b.HasOne(x => x.Pharmacy)
            .WithMany()
            .HasForeignKey(x => x.PharmacyId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.Batch)
            .WithMany()
            .HasForeignKey(x => x.BatchId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
