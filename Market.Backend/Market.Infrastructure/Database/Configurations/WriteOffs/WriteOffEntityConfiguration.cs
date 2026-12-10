namespace Market.Infrastructure.Database.Configurations.WriteOffs;

/// <summary>
/// Polica (#20): EF Core Fluent API mapping of <see cref="WriteOffEntity"/> to the "WriteOffs" table.
/// Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.OnModelCreating.
/// </summary>
public sealed class WriteOffEntityConfiguration : IEntityTypeConfiguration<WriteOffEntity>
{
    public void Configure(EntityTypeBuilder<WriteOffEntity> b)
    {
        // The entity's methods check every rule first; the database refuses a broken row in any case.
        b.ToTable("WriteOffs", t =>
        {
            // Issue #20: Quantity > 0.
            t.HasCheckConstraint("CK_WriteOffs_Quantity", "[Quantity] > 0");

            // Approve and Reject both set the decision time AND the user (as in StockTransfers, #18).
            t.HasCheckConstraint("CK_WriteOffs_Decision",
                "([ApprovedAt] IS NULL AND [ApprovedById] IS NULL) OR " +
                "([ApprovedAt] IS NOT NULL AND [ApprovedById] IS NOT NULL)");

            // 3 = Rejected (WriteOffStatus): a rejection without a note is impossible.
            t.HasCheckConstraint("CK_WriteOffs_RejectionNote", "[Status] <> 3 OR [RejectionNote] IS NOT NULL");

            // 2 = Approved: the cost snapshot is set exactly for the approved ones (a loss without a price could not be
            // valued; a pending or rejected write-off has no loss).
            t.HasCheckConstraint("CK_WriteOffs_UnitCostSnapshot",
                "([Status] = 2 AND [UnitCostSnapshot] IS NOT NULL) OR ([Status] <> 2 AND [UnitCostSnapshot] IS NULL)");
        });

        b.HasKey(x => x.Id);

        // int column: 1 = Pending, 2 = Approved, 3 = Rejected.
        b.Property(x => x.Status).IsRequired();

        b.Property(x => x.Note)
            .HasMaxLength(WriteOffEntity.Constraints.NoteMaxLength);

        b.Property(x => x.RejectionNote)
            .HasMaxLength(WriteOffEntity.Constraints.RejectionNoteMaxLength);

        // decimal(18,4), the same precision as StockItem.AverageUnitCost it is copied from.
        b.Property(x => x.UnitCostSnapshot)
            .HasPrecision(18, 4);

        // SQL Server rowversion, used by EF Core as a concurrency token (see WriteOffEntity.RowVersion).
        b.Property(x => x.RowVersion)
            .IsRowVersion();

        // Every proposal sums the Pending write-offs of ONE stock item; the list filters by status. Also serves the FK.
        b.HasIndex(x => new { x.StockItemId, x.Status });

        // The loss report: approved write-offs in a range of approval dates.
        b.HasIndex(x => new { x.Status, x.ApprovedAt });

        // Restrict everywhere: stock items, reasons and users are never hard-deleted, and a write-off is a record of a
        // loss that must not disappear with them. (A reason is soft-deleted; the in-use check is in its delete handler.)
        b.HasOne(x => x.StockItem)
            .WithMany()
            .HasForeignKey(x => x.StockItemId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.WriteOffReason)
            .WithMany()
            .HasForeignKey(x => x.WriteOffReasonId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.RequestedBy)
            .WithMany()
            .HasForeignKey(x => x.RequestedById)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.ApprovedBy)
            .WithMany()
            .HasForeignKey(x => x.ApprovedById)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
