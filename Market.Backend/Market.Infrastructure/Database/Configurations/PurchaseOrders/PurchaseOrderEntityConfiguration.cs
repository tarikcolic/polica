namespace Market.Infrastructure.Database.Configurations.PurchaseOrders;

/// <summary>
/// Polica (#12): EF Core Fluent API mapping of <see cref="PurchaseOrderEntity"/> to the "PurchaseOrders" table.
/// Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.OnModelCreating, where the
/// SQL Server SEQUENCE for the numbers is declared too (a sequence belongs to the model, not to one entity).
/// </summary>
public sealed class PurchaseOrderEntityConfiguration : IEntityTypeConfiguration<PurchaseOrderEntity>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderEntity> b)
    {
        b.ToTable("PurchaseOrders");

        b.HasKey(x => x.Id);

        b.Property(x => x.Number)
            .IsRequired()
            .HasMaxLength(PurchaseOrderEntity.Constraints.NumberMaxLength);

        // Unique number. The sequence already hands out every value only once, even to two requests at the same
        // moment ("max + 1" could give both the same number); the index is the database's own guarantee on top of it.
        // Filtered like every other unique index in the project (soft-deleted rows do not count).
        b.HasIndex(x => x.Number)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // int column (EF's default mapping for an enum): 1 = Draft ... 5 = Cancelled.
        b.Property(x => x.Status)
            .IsRequired();

        // DateOnly → SQL "date" (no time part); written explicitly so the column type is visible here.
        b.Property(x => x.ExpectedAt)
            .HasColumnType("date");

        b.Property(x => x.Note)
            .HasMaxLength(PurchaseOrderEntity.Constraints.NoteMaxLength);

        // The list of a manager always filters by pharmacy and often by status (ListPurchaseOrdersQueryHandler).
        // The index also serves the PharmacyId foreign key, so EF does not create a separate one.
        b.HasIndex(x => new { x.PharmacyId, x.Status });

        // The supplier deactivation rule (#9, added here) asks "does this supplier have an order in status Sent or
        // PartiallyReceived?". The index also serves the SupplierId foreign key.
        b.HasIndex(x => new { x.SupplierId, x.Status });

        // Many orders → one pharmacy / supplier / creating user. Restrict everywhere: those rows are only ever
        // deactivated or soft-deleted, and a hard DELETE must not silently take orders with it.
        b.HasOne(x => x.Pharmacy)
            .WithMany()
            .HasForeignKey(x => x.PharmacyId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.Supplier)
            .WithMany()
            .HasForeignKey(x => x.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.CreatedBy)
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);

        // One order → many lines. Cascade: a line cannot exist without its order. In practice orders are never hard-
        // deleted; what matters is the other effect of a required relationship: a line REMOVED from Items (a draft
        // edit) becomes an orphan, and EF deletes it on SaveChanges (see PurchaseOrderEntity.SyncLines).
        b.HasMany(x => x.Items)
            .WithOne(x => x.PurchaseOrder)
            .HasForeignKey(x => x.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        // Items has only a getter; EF reads and fills the private _items list directly (Field access), so the only way
        // to change the lines stays the entity's own methods.
        b.Navigation(x => x.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
