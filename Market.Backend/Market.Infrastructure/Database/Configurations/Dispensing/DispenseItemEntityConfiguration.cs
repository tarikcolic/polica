namespace Market.Infrastructure.Database.Configurations.Dispensing;

/// <summary>
/// Polica (#15): EF Core Fluent API mapping of <see cref="DispenseItemEntity"/> to the "DispenseItems" table (one row per
/// batch used by a dispense).
/// </summary>
public sealed class DispenseItemEntityConfiguration : IEntityTypeConfiguration<DispenseItemEntity>
{
    public void Configure(EntityTypeBuilder<DispenseItemEntity> b)
    {
        // A row always takes at least one pack (the allocator never creates an empty allocation); the database's guard.
        b.ToTable("DispenseItems", t =>
            t.HasCheckConstraint("CK_DispenseItems_Quantity", "[Quantity] > 0"));

        b.HasKey(x => x.Id);

        // decimal(18,4), as in the ER diagram: a copy of StockItem.AverageUnitCost, which has 4 decimals (#13).
        b.Property(x => x.UnitCostSnapshot)
            .HasPrecision(18, 4);

        // The relationship to the dispense (DispenseId, Cascade) is configured on the other side, in
        // DispenseEntityConfiguration (HasMany(x => x.Items)).

        // Restrict: a stock item is never deleted (it stays at Quantity 0 with its history), and the row must keep
        // pointing to the lot it came from. EF creates an index on StockItemId for the FK.
        b.HasOne(x => x.StockItem)
            .WithMany()
            .HasForeignKey(x => x.StockItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
