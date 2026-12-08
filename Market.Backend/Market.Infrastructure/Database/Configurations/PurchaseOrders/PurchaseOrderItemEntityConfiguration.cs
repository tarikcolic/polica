namespace Market.Infrastructure.Database.Configurations.PurchaseOrders;

/// <summary>
/// Polica (#12): EF Core Fluent API mapping of <see cref="PurchaseOrderItemEntity"/> to the "PurchaseOrderItems" table.
/// The relationship to the order is configured on the order's side (PurchaseOrderEntityConfiguration).
/// </summary>
public sealed class PurchaseOrderItemEntityConfiguration : IEntityTypeConfiguration<PurchaseOrderItemEntity>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderItemEntity> b)
    {
        // The quantity rules as CHECK constraints: the last guard in the database behind the validator and the
        // entity's methods (a script or a bug cannot store a negative or an over-received quantity).
        b.ToTable("PurchaseOrderItems", t =>
        {
            t.HasCheckConstraint("CK_PurchaseOrderItems_OrderedQuantity", "[OrderedQuantity] > 0");
            t.HasCheckConstraint("CK_PurchaseOrderItems_ReceivedQuantity",
                "[ReceivedQuantity] >= 0 AND [ReceivedQuantity] <= [OrderedQuantity]");
        });

        b.HasKey(x => x.Id);

        // Polica (#13): rowversion concurrency token, so two goods receipts of the same line at the same moment cannot
        // both raise ReceivedQuantity (see PurchaseOrderItemEntity.RowVersion).
        b.Property(x => x.RowVersion)
            .IsRowVersion();

        // Issue #12: unique (PurchaseOrderId, MedicationId), one line per medication in an order. Not filtered: lines
        // have no IsDeleted (a removed draft line is really deleted, see PurchaseOrderItemEntity).
        // The index also serves the PurchaseOrderId foreign key (it is the first column).
        b.HasIndex(x => new { x.PurchaseOrderId, x.MedicationId })
            .IsUnique();

        // Many lines → one medication. Restrict: a medication that was ordered cannot be hard-deleted (it is only
        // ever deactivated, #10).
        b.HasOne(x => x.Medication)
            .WithMany()
            .HasForeignKey(x => x.MedicationId)
            .OnDelete(DeleteBehavior.Restrict);

        // The order has the global soft-delete filter (BaseEntity) and is the REQUIRED end of this relationship. EF Core
        // warns about that combination at startup, because a line could then be loaded without its (filtered) order.
        // The fix EF recommends is a matching filter here: a line is visible only while its order is. Orders are never
        // deleted (only cancelled), so in practice this filter never hides anything.
        b.HasQueryFilter(x => !x.PurchaseOrder.IsDeleted);
    }
}
