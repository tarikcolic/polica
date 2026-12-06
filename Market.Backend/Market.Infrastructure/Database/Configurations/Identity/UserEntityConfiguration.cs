namespace Market.Infrastructure.Database.Configurations.Identity;

public sealed class UserEntityConfiguration : IEntityTypeConfiguration<MarketUserEntity>
{
    public void Configure(EntityTypeBuilder<MarketUserEntity> b)
    {
        b.ToTable("Users");

        b.HasKey(x => x.Id);

        // RegisterCommandHandler checks the email first and returns 409; this index is the last guard.
        // Unique only among non-deleted users: a soft-deleted user keeps its row,
        // and without the filter its email could never be registered again.
        b.HasIndex(x => x.Email)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        b.Property(x => x.Firstname)
            .IsRequired()
            .HasMaxLength(MarketUserEntity.Constraints.FirstnameMaxLength);

        b.Property(x => x.Lastname)
            .IsRequired()
            .HasMaxLength(MarketUserEntity.Constraints.LastnameMaxLength);

        b.Property(x => x.Email)
            .IsRequired()
            .HasMaxLength(MarketUserEntity.Constraints.EmailMaxLength);

        b.Property(x => x.PasswordHash)
            .IsRequired();

        b.Property(x => x.Address)
            .HasMaxLength(MarketUserEntity.Constraints.AddressMaxLength);

        b.Property(x => x.City)
            .HasMaxLength(MarketUserEntity.Constraints.CityMaxLength);

        // Roles
        b.Property(x => x.IsAdmin)
            .HasDefaultValue(false);

        b.Property(x => x.IsManager)
            .HasDefaultValue(false);

        // No HasDefaultValue(true) for IsEmployee/IsEnabled: EF Core does not send a bool that has the
        // CLR default (false) when the column has a database default, so "false" could never be saved -
        // the database would silently store "true". Defaults belong in the entity (IsEnabled = true).

        b.Property(x => x.TokenVersion)
            .HasDefaultValue(0);

        // Navigation
        b.HasMany(x => x.RefreshTokens)
            .WithOne(x => x.User)
            .HasForeignKey(x => x.UserId);

        // Polica (#8): Role is computed from IsAdmin/IsManager/IsEmployee (MarketUserEntity.Role), not a column.
        // EF would skip it anyway (no setter); Ignore makes that explicit for the reader.
        b.Ignore(x => x.Role);

        // Polica (#8): many users → one pharmacy (nullable: the administrator has none).
        // WithMany() without a collection: PharmacyEntity does not need a list of its users, queries start from
        // Users (e.g. the manager name in the pharmacy list). Restrict: SQL Server refuses to delete a pharmacy that
        // still has employees, instead of Cascade (would delete the users) or SetNull (would silently leave a
        // manager without a pharmacy, which the business rules forbid). Pharmacies are deactivated, never deleted.
        b.HasOne(x => x.Pharmacy)
            .WithMany()
            .HasForeignKey(x => x.PharmacyId)
            .OnDelete(DeleteBehavior.Restrict);

        // Polica (#8): "at most one ACTIVE manager per pharmacy", enforced by the database as well.
        // A filtered unique index: it only contains the rows that match the filter (enabled, not deleted managers
        // that have a pharmacy), and among those rows PharmacyId must be unique. Pharmacists, administrators,
        // disabled managers and deleted users are not in the index, so a pharmacy can have many of those.
        // The employee handlers check the same rule first and return a field error on "pharmacyId"; this index is
        // the last guard when two admins save at the same moment (the second save fails → DbUpdateException → 409).
        // Named indexes (the string argument): EF allows two indexes on the same column only when they have names.
        b.HasIndex(x => x.PharmacyId, "IX_Users_PharmacyId_OneActiveManager")
            .IsUnique()
            .HasFilter("[IsManager] = 1 AND [IsEnabled] = 1 AND [IsDeleted] = 0 AND [PharmacyId] IS NOT NULL");

        // Plain index on the foreign key for every user of a pharmacy (the filtered one above contains only managers),
        // e.g. the employee list filtered by pharmacy.
        b.HasIndex(x => x.PharmacyId, "IX_Users_PharmacyId");
    }
}
