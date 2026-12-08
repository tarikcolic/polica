namespace Market.Infrastructure.Database.Configurations.Stock;

/// <summary>
/// Polica (#13): EF Core Fluent API mapping of <see cref="BatchEntity"/> to the "Batches" table.
/// Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.OnModelCreating.
/// </summary>
public sealed class BatchEntityConfiguration : IEntityTypeConfiguration<BatchEntity>
{
    public void Configure(EntityTypeBuilder<BatchEntity> b)
    {
        // Last guard of the date rule (the validator and BatchEntity.Create check it first).
        b.ToTable("Batches", t =>
            t.HasCheckConstraint("CK_Batches_ExpiryAfterManufacture", "[ExpiryDate] > [ManufactureDate]"));

        b.HasKey(x => x.Id);

        b.Property(x => x.LotNumber)
            .IsRequired()
            .HasMaxLength(BatchEntity.Constraints.LotNumberMaxLength);

        // DateOnly → SQL "date"; written explicitly so the column type is visible here.
        b.Property(x => x.ManufactureDate).HasColumnType("date");
        b.Property(x => x.ExpiryDate).HasColumnType("date");

        b.Property(x => x.IsRecalled).IsRequired();

        // Issue #13: unique (MedicationId, LotNumber): one lot of one medication is ONE batch in the whole chain, so a
        // second receipt of the lot (in any pharmacy) finds this row. The handler looks it up first; the index is the
        // guard against two receipts creating it at the same moment. It also serves the MedicationId foreign key.
        b.HasIndex(x => new { x.MedicationId, x.LotNumber })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // Expiry is what FEFO (#15) sorts by and what the daily alert job (#16) scans.
        b.HasIndex(x => x.ExpiryDate);

        b.HasOne(x => x.Medication)
            .WithMany()
            .HasForeignKey(x => x.MedicationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
