namespace Market.Infrastructure.Database.Configurations.Settings;

/// <summary>
/// Polica (#11): EF Core Fluent API mapping of <see cref="AppSettingsEntity"/> to the "AppSettings" table, including
/// the one seeded row. Picked up automatically by ApplyConfigurationsFromAssembly in DatabaseConfiguration.
/// </summary>
public sealed class AppSettingsEntityConfiguration : IEntityTypeConfiguration<AppSettingsEntity>
{
    public void Configure(EntityTypeBuilder<AppSettingsEntity> b)
    {
        b.HasKey(x => x.Id);

        // The Id is not an IDENTITY column: the one row always has Id = 1 (set in code and in the seed below).
        b.Property(x => x.Id).ValueGeneratedNever();

        b.ToTable("AppSettings", t =>
        {
            // The table can hold ONE row only: the primary key forbids two rows with the same Id, and this CHECK
            // forbids any Id other than 1. So "single row" is a rule of the database, not just a convention.
            t.HasCheckConstraint("CK_AppSettings_SingleRow", $"[Id] = {AppSettingsEntity.SingletonId}");

            // The same rules as UpdateAppSettingsCommandValidator, as the last guard in the database.
            t.HasCheckConstraint("CK_AppSettings_ExpiryAlertThresholds",
                "[ExpiryAlertSecondThresholdDays] > 0 AND " +
                "[ExpiryAlertSecondThresholdDays] < [ExpiryAlertFirstThresholdDays] AND " +
                $"[ExpiryAlertFirstThresholdDays] <= {AppSettingsEntity.Constraints.ExpiryAlertFirstThresholdMaxDays}");

            t.HasCheckConstraint("CK_AppSettings_MinShelfLifeOnReceiptDays",
                "[MinShelfLifeOnReceiptDays] > 0 AND " +
                $"[MinShelfLifeOnReceiptDays] <= {AppSettingsEntity.Constraints.MinShelfLifeOnReceiptMaxDays}");

            t.HasCheckConstraint("CK_AppSettings_TransferSuggestionLookbackDays",
                "[TransferSuggestionLookbackDays] > 0 AND " +
                $"[TransferSuggestionLookbackDays] <= {AppSettingsEntity.Constraints.TransferSuggestionLookbackMaxDays}");
        });

        // The one row, with the default values, in every environment (HasData → part of the migration), like the
        // reference data in StaticDataSeeder. It lives here and not in StaticDataSeeder because it is not a list of
        // reference rows but the table's single row; the values come from AppSettingsEntity.Defaults.
        b.HasData(new AppSettingsEntity
        {
            Id = AppSettingsEntity.SingletonId,
            ExpiryAlertFirstThresholdDays = AppSettingsEntity.Defaults.ExpiryAlertFirstThresholdDays,
            ExpiryAlertSecondThresholdDays = AppSettingsEntity.Defaults.ExpiryAlertSecondThresholdDays,
            MinShelfLifeOnReceiptDays = AppSettingsEntity.Defaults.MinShelfLifeOnReceiptDays,
            TransferSuggestionLookbackDays = AppSettingsEntity.Defaults.TransferSuggestionLookbackDays
        });
    }
}
