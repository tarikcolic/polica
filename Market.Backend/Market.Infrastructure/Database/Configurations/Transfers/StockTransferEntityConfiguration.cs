namespace Market.Infrastructure.Database.Configurations.Transfers;

/// <summary>
/// Polica (#18): EF Core Fluent API mapping of <see cref="StockTransferEntity"/> to the "StockTransfers" table.
/// Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.OnModelCreating.
/// </summary>
public sealed class StockTransferEntityConfiguration : IEntityTypeConfiguration<StockTransferEntity>
{
    public void Configure(EntityTypeBuilder<StockTransferEntity> b)
    {
        // Issue #18: Quantity > 0. The entity's Request() checks it first; the database refuses it in any case.
        // The decision pair is filled together (Approve and Reject both set the time AND the user), like the
        // acknowledgement pair of ExpiryAlerts (#16), and a rejected transfer always has its note.
        b.ToTable("StockTransfers", t =>
        {
            t.HasCheckConstraint("CK_StockTransfers_Quantity", "[Quantity] > 0");
            t.HasCheckConstraint("CK_StockTransfers_Decision",
                "([ApprovedAt] IS NULL AND [ApprovedById] IS NULL) OR " +
                "([ApprovedAt] IS NOT NULL AND [ApprovedById] IS NOT NULL)");
            // 3 = Rejected (StockTransferStatus): a rejection without a note is impossible.
            t.HasCheckConstraint("CK_StockTransfers_RejectionNote", "[Status] <> 3 OR [RejectionNote] IS NOT NULL");

            // Polica (#19): Ship() sets the time, the user AND the cost snapshot together, so all three are empty (not
            // shipped yet) or all three are filled. A shipped transfer without a cost could not be received.
            t.HasCheckConstraint("CK_StockTransfers_Shipment",
                "([ShippedAt] IS NULL AND [ShippedById] IS NULL AND [UnitCostSnapshot] IS NULL) OR " +
                "([ShippedAt] IS NOT NULL AND [ShippedById] IS NOT NULL AND [UnitCostSnapshot] IS NOT NULL)");

            // Polica (#19): Receive() sets the time and the user together, and only a shipped transfer can be received.
            t.HasCheckConstraint("CK_StockTransfers_Receipt",
                "([ReceivedAt] IS NULL AND [ReceivedById] IS NULL) OR " +
                "([ReceivedAt] IS NOT NULL AND [ReceivedById] IS NOT NULL AND [ShippedAt] IS NOT NULL)");
        });

        b.HasKey(x => x.Id);

        // int column (EF's default mapping for an enum): 1 = Requested ... 6 = Cancelled.
        b.Property(x => x.Status).IsRequired();

        b.Property(x => x.Reason)
            .IsRequired()
            .HasMaxLength(StockTransferEntity.Constraints.ReasonMaxLength);

        b.Property(x => x.RejectionNote)
            .HasMaxLength(StockTransferEntity.Constraints.RejectionNoteMaxLength);

        // decimal(18,4), the same precision as StockItem.AverageUnitCost it is copied from (#19).
        b.Property(x => x.UnitCostSnapshot)
            .HasPrecision(18, 4);

        // SQL Server rowversion, used by EF Core as a concurrency token (see StockTransferEntity.RowVersion).
        b.Property(x => x.RowVersion)
            .IsRowVersion();

        // The INCOMING tab of a destination filters by ToPharmacyId (and often by status). Also serves the FK.
        b.HasIndex(x => new { x.ToPharmacyId, x.Status });

        // The OUTGOING tab joins the source stock items of a pharmacy, and every new request sums the open transfers of
        // ONE stock item (Requested + Approved). Also serves the FK.
        b.HasIndex(x => new { x.FromStockItemId, x.Status });

        // Restrict everywhere: stock items, pharmacies and users are never hard-deleted, and a transfer is a record that
        // must not disappear with them.
        b.HasOne(x => x.FromStockItem)
            .WithMany()
            .HasForeignKey(x => x.FromStockItemId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.ToPharmacy)
            .WithMany()
            .HasForeignKey(x => x.ToPharmacyId)
            .OnDelete(DeleteBehavior.Restrict);

        // Four FKs to Users (requested, decided, shipped, received): each one its own relationship, all Restrict
        // (SQL Server would refuse several cascade paths to the same table anyway).
        b.HasOne(x => x.RequestedBy)
            .WithMany()
            .HasForeignKey(x => x.RequestedById)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.ApprovedBy)
            .WithMany()
            .HasForeignKey(x => x.ApprovedById)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.ShippedBy)
            .WithMany()
            .HasForeignKey(x => x.ShippedById)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.ReceivedBy)
            .WithMany()
            .HasForeignKey(x => x.ReceivedById)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
