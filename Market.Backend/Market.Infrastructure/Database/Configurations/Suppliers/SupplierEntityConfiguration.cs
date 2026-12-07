namespace Market.Infrastructure.Database.Configurations.Suppliers;

/// <summary>
/// Polica (#9): EF Core Fluent API mapping of <see cref="SupplierEntity"/> to the "Suppliers" table.
/// Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.OnModelCreating.
/// </summary>
public sealed class SupplierEntityConfiguration : IEntityTypeConfiguration<SupplierEntity>
{
    public void Configure(EntityTypeBuilder<SupplierEntity> b)
    {
        b.ToTable("Suppliers");

        b.HasKey(x => x.Id);

        // Column sizes come from SupplierEntity.Constraints, the same numbers the validators use.
        b.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(SupplierEntity.Constraints.NameMaxLength);

        // nvarchar(13): always exactly 13 digits (validator), so the column is never longer than that.
        b.Property(x => x.TaxNumber)
            .IsRequired()
            .HasMaxLength(SupplierEntity.Constraints.TaxNumberLength);

        b.Property(x => x.Email)
            .IsRequired()
            .HasMaxLength(SupplierEntity.Constraints.EmailMaxLength);

        b.Property(x => x.Phone)
            .IsRequired()
            .HasMaxLength(SupplierEntity.Constraints.PhoneMaxLength);

        b.Property(x => x.Address)
            .IsRequired()
            .HasMaxLength(SupplierEntity.Constraints.AddressMaxLength);

        // bit NOT NULL without HasDefaultValue: with a database default EF Core would not send "false" (the CLR
        // default), see UserEntityConfiguration. The entity's own default (true) is used instead.
        b.Property(x => x.IsActive)
            .IsRequired();

        // Unique JIB. The Create/Update handlers check it first and return a field error on "taxNumber"; this index
        // is the last guard when two requests pass that check at the same time (the second INSERT then fails with
        // DbUpdateException → 409). Filtered to rows that are not soft-deleted, like every other unique index in the
        // project, so it matches the handler check (the global query filter hides deleted rows too).
        b.HasIndex(x => x.TaxNumber)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // Many suppliers → one city (the Cities table from #7). Restrict: a city used by a supplier cannot be
        // deleted (instead of Cascade, which would silently delete the suppliers with it).
        b.HasOne(x => x.City)
            .WithMany()
            .HasForeignKey(x => x.CityId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
