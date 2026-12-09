namespace Market.Infrastructure.Database.Configurations.Stock;

/// <summary>
/// Polica (#13): EF Core Fluent API mapping of <see cref="StockMovementEntity"/> to the "StockMovements" table (the
/// stock log).
/// </summary>
public sealed class StockMovementEntityConfiguration : IEntityTypeConfiguration<StockMovementEntity>
{
    public void Configure(EntityTypeBuilder<StockMovementEntity> b)
    {
        // A movement never has a zero change (it would mean "nothing happened").
        b.ToTable("StockMovements", t =>
            t.HasCheckConstraint("CK_StockMovements_QuantityChange", "[QuantityChange] <> 0"));

        b.HasKey(x => x.Id);

        b.Property(x => x.Type).IsRequired();

        // The item card (R2) lists the movements of one stock item by time.
        b.HasIndex(x => new { x.StockItemId, x.OccurredAt });

        // All Restrict: a log row must never disappear because its stock item, user or document was deleted.
        b.HasOne(x => x.StockItem)
            .WithMany()
            .HasForeignKey(x => x.StockItemId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Nullable FK: set only for Type = Receipt. #15, #19 and #20 add their own nullable FK in the same way.
        b.HasOne(x => x.GoodsReceiptItem)
            .WithMany()
            .HasForeignKey(x => x.GoodsReceiptItemId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Polica (#15): nullable FK, set only for Type = Dispense (StockMovementEntity.ForDispense).
        b.HasOne(x => x.DispenseItem)
            .WithMany()
            .HasForeignKey(x => x.DispenseItemId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
