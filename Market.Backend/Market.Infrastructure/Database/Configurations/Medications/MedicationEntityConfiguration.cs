namespace Market.Infrastructure.Database.Configurations.Medications;

/// <summary>
/// Polica (#10): EF Core Fluent API mapping of <see cref="MedicationEntity"/> to the "Medications" table.
/// Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.OnModelCreating.
/// </summary>
public sealed class MedicationEntityConfiguration : IEntityTypeConfiguration<MedicationEntity>
{
    public void Configure(EntityTypeBuilder<MedicationEntity> b)
    {
        b.ToTable("Medications");

        b.HasKey(x => x.Id);

        // Column sizes come from MedicationEntity.Constraints, the same numbers the validators use.
        b.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(MedicationEntity.Constraints.NameMaxLength);

        // nvarchar(7): always exactly 7 characters (validator).
        b.Property(x => x.AtcCode)
            .IsRequired()
            .HasMaxLength(MedicationEntity.Constraints.AtcCodeLength);

        b.Property(x => x.Strength)
            .IsRequired()
            .HasMaxLength(MedicationEntity.Constraints.StrengthMaxLength);

        // Database guards for the two number rules (the validators give the readable message first).
        // A CHECK constraint rejects a wrong value even if it reaches the table some other way (a script, a bug).
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Medications_PackSize", "[PackSize] > 0");
            t.HasCheckConstraint("CK_Medications_MinStockLevel", "[MinStockLevel] >= 0");
        });

        // bit NOT NULL without HasDefaultValue (see UserEntityConfiguration): the entity's default is used.
        b.Property(x => x.IsActive)
            .IsRequired();

        // Business key from issue #10: the same name + strength + pack size from the same manufacturer is the same
        // medication. ("Paracetamol 500 mg, 20 kom" from Bosnalijek and from Hemofarm are two different medications;
        // so are the 10 and the 20 tablet packs.) The handlers check it first and return a field error; this filtered
        // unique index is the last guard. SQL Server's default collation is case-insensitive, so "paracetamol" and
        // "Paracetamol" collide here as well.
        b.HasIndex(x => new { x.Name, x.Strength, x.PackSize, x.ManufacturerId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // Search indexes (issue #10): the name for "contains" and the ATC code for "starts with". An index helps
        // the ATC prefix search directly (LIKE 'N02%' can seek); for the name it at least narrows what SQL Server
        // has to read compared to the whole table. The ATC index also serves the ATC sort.
        b.HasIndex(x => x.Name);
        b.HasIndex(x => x.AtcCode);

        // Many medications → one manufacturer / one dosage form (code lists from #6). Restrict: SQL Server refuses
        // a hard DELETE of a code list row that a medication still uses. The code lists use SOFT delete (an UPDATE),
        // which a foreign key cannot see, so the delete handlers also check "in use" in code (#10).
        b.HasOne(x => x.Manufacturer)
            .WithMany()
            .HasForeignKey(x => x.ManufacturerId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.DosageForm)
            .WithMany()
            .HasForeignKey(x => x.DosageFormId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
