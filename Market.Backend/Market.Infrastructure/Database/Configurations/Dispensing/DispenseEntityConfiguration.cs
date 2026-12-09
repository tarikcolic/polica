namespace Market.Infrastructure.Database.Configurations.Dispensing;

/// <summary>
/// Polica (#15): EF Core Fluent API mapping of <see cref="DispenseEntity"/> to the "Dispenses" table.
/// Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.OnModelCreating, where the
/// SEQUENCE for the numbers (DispenseNumbers) is declared.
/// </summary>
public sealed class DispenseEntityConfiguration : IEntityTypeConfiguration<DispenseEntity>
{
    public void Configure(EntityTypeBuilder<DispenseEntity> b)
    {
        // Issue #15: "Type Prescription → PrescriptionNumber required", as the database's own last guard (the validator
        // and DispenseEntity.Create check it first). 1 = DispenseType.Prescription (the enum is stored as an int).
        // Read as: "either it is not a prescription, or it has a number".
        b.ToTable("Dispenses", t =>
            t.HasCheckConstraint("CK_Dispenses_PrescriptionNumber", "[Type] <> 1 OR [PrescriptionNumber] IS NOT NULL"));

        b.HasKey(x => x.Id);

        b.Property(x => x.Number)
            .IsRequired()
            .HasMaxLength(DispenseEntity.Constraints.NumberMaxLength);

        // Unique number. The sequence already never repeats a value; the index is the database's own guarantee on top of
        // it. Filtered like every other unique index in the project (soft-deleted rows do not count).
        b.HasIndex(x => x.Number)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // int column: 1 = Prescription, 2 = OverTheCounter.
        b.Property(x => x.Type)
            .IsRequired();

        b.Property(x => x.PrescriptionNumber)
            .HasMaxLength(DispenseEntity.Constraints.PrescriptionNumberMaxLength);

        // The history (ListDispensesQueryHandler) always filters by pharmacy and by a date range, newest first; the
        // transfer suggestion (#17) sums the dispensed quantities per pharmacy over the last N days. Both are served by
        // this index (ER diagram note). It also serves the PharmacyId foreign key, so EF does not create a separate one.
        b.HasIndex(x => new { x.PharmacyId, x.DispensedAt });

        // Many dispenses → one pharmacy / one user. Restrict: a dispense is a permanent record; a pharmacy or user is
        // only ever deactivated, and a hard DELETE must not silently take the history with it.
        b.HasOne(x => x.Pharmacy)
            .WithMany()
            .HasForeignKey(x => x.PharmacyId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.Pharmacist)
            .WithMany()
            .HasForeignKey(x => x.PharmacistId)
            .OnDelete(DeleteBehavior.Restrict);

        // One dispense → many rows, the same "document with lines" shape as PurchaseOrder → PurchaseOrderItem (#12).
        // Cascade: a row cannot exist without its dispense. (A dispense is never deleted, and the StockMovement → row
        // FK is Restrict, so the database would refuse such a delete anyway while movements point to the rows.)
        b.HasMany(x => x.Items)
            .WithOne(x => x.Dispense)
            .HasForeignKey(x => x.DispenseId)
            .OnDelete(DeleteBehavior.Cascade);

        // Items has only a getter; EF reads and fills the private _items list directly (Field access), so the only way
        // to add rows stays DispenseEntity.AddItem.
        b.Navigation(x => x.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
