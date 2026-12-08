namespace Market.Infrastructure.Database.Configurations.PurchaseOrders;

/// <summary>
/// Polica (#13): EF Core Fluent API mapping of <see cref="GoodsReceiptItemEntity"/> to the "GoodsReceiptItems" table.
/// </summary>
public sealed class GoodsReceiptItemEntityConfiguration : IEntityTypeConfiguration<GoodsReceiptItemEntity>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptItemEntity> b)
    {
        // The same rules as the validator, as the last guard in the database.
        b.ToTable("GoodsReceiptItems", t =>
        {
            t.HasCheckConstraint("CK_GoodsReceiptItems_Quantity", "[Quantity] > 0");
            t.HasCheckConstraint("CK_GoodsReceiptItems_UnitCost", "[UnitCost] > 0");
        });

        b.HasKey(x => x.Id);

        // decimal(18,4), as in the ER diagram and like StockItem.AverageUnitCost: the receipt price feeds the average.
        b.Property(x => x.UnitCost)
            .HasPrecision(18, 4);

        b.Property(x => x.DeliveryNoteNumber)
            .IsRequired()
            .HasMaxLength(GoodsReceiptItemEntity.Constraints.DeliveryNoteNumberMaxLength);

        // Restrict everywhere: a receipt is a permanent record. (A purchase order line with receipts cannot be removed
        // anyway: lines change only in Draft, and receipts exist only for sent orders.)
        b.HasOne(x => x.PurchaseOrderItem)
            .WithMany()
            .HasForeignKey(x => x.PurchaseOrderItemId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.Batch)
            .WithMany()
            .HasForeignKey(x => x.BatchId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.ReceivedBy)
            .WithMany()
            .HasForeignKey(x => x.ReceivedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
