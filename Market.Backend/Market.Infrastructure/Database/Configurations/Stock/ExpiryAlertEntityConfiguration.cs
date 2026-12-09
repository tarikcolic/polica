namespace Market.Infrastructure.Database.Configurations.Stock;

/// <summary>
/// Polica (#16): EF Core Fluent API mapping of <see cref="ExpiryAlertEntity"/> to the "ExpiryAlerts" table.
/// </summary>
public sealed class ExpiryAlertEntityConfiguration : IEntityTypeConfiguration<ExpiryAlertEntity>
{
    public void Configure(EntityTypeBuilder<ExpiryAlertEntity> b)
    {
        // An alert is either not acknowledged at all, or acknowledged with BOTH the time and the user: the two columns
        // are set together by ExpiryAlertEntity.Acknowledge, and the database refuses a half-filled pair.
        b.ToTable("ExpiryAlerts", t =>
            t.HasCheckConstraint("CK_ExpiryAlerts_Acknowledged",
                "([AcknowledgedAt] IS NULL AND [AcknowledgedById] IS NULL) OR " +
                "([AcknowledgedAt] IS NOT NULL AND [AcknowledgedById] IS NOT NULL)"));

        b.HasKey(x => x.Id);

        // int columns: Level 1..3 (First, Second, Expired), Resolution 0..3 (None ... SoldOut).
        b.Property(x => x.Level).IsRequired();
        b.Property(x => x.Resolution).IsRequired();

        // Issue #16: unique (StockItemId, Level) = one alert per stock item and level. This is what makes the job
        // idempotent and protects it when two runs overlap (the second insert of the same pair fails). Filtered like
        // every unique index in the project; it also serves the StockItemId foreign key.
        b.HasIndex(x => new { x.StockItemId, x.Level })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // The header badge counts "unacknowledged and open" alerts on every navigation; this index covers that filter.
        b.HasIndex(x => new { x.AcknowledgedAt, x.Resolution });

        // Restrict: a stock item is never deleted (it stays at 0 with its history), and neither is a user.
        b.HasOne(x => x.StockItem)
            .WithMany()
            .HasForeignKey(x => x.StockItemId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.AcknowledgedBy)
            .WithMany()
            .HasForeignKey(x => x.AcknowledgedById)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
