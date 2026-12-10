using Market.Application.Abstractions;

namespace Market.Infrastructure.Database;

public partial class DatabaseContext : DbContext, IAppDbContext
{
    public DbSet<MarketUserEntity> Users => Set<MarketUserEntity>();
    public DbSet<RefreshTokenEntity> RefreshTokens => Set<RefreshTokenEntity>();
    public DbSet<PasswordResetTokenEntity> PasswordResetTokens => Set<PasswordResetTokenEntity>();

    // Polica (#6): code lists (tables Manufacturers, DosageForms, WriteOffReasons). The table mapping
    // is in Configurations/CodeLists, the seeded rows in Seeders/StaticDataSeeder and DynamicDataSeeder.
    public DbSet<ManufacturerEntity> Manufacturers => Set<ManufacturerEntity>();
    public DbSet<DosageFormEntity> DosageForms => Set<DosageFormEntity>();
    public DbSet<WriteOffReasonEntity> WriteOffReasons => Set<WriteOffReasonEntity>();

    // Polica (#7): tables Cities and Pharmacies. Mapping in Configurations/CodeLists/CityEntityConfiguration and
    // Configurations/Pharmacies; cities are seeded in StaticDataSeeder, demo pharmacies in DynamicDataSeeder.
    public DbSet<CityEntity> Cities => Set<CityEntity>();
    public DbSet<PharmacyEntity> Pharmacies => Set<PharmacyEntity>();

    // Polica (#9): table Suppliers. Mapping in Configurations/Suppliers; demo suppliers in DynamicDataSeeder.
    public DbSet<SupplierEntity> Suppliers => Set<SupplierEntity>();

    // Polica (#10): table Medications (the catalog). Mapping in Configurations/Medications; demo rows in
    // DynamicDataSeeder.
    public DbSet<MedicationEntity> Medications => Set<MedicationEntity>();

    // Polica (#11): table AppSettings, exactly one row (Id = 1), seeded in Configurations/Settings.
    public DbSet<AppSettingsEntity> AppSettings => Set<AppSettingsEntity>();

    // Polica (#12): tables PurchaseOrders and PurchaseOrderItems. Mapping in Configurations/PurchaseOrders; the number
    // sequence is declared in DatabaseConfiguration.OnModelCreating.
    public DbSet<PurchaseOrderEntity> PurchaseOrders => Set<PurchaseOrderEntity>();
    public DbSet<PurchaseOrderItemEntity> PurchaseOrderItems => Set<PurchaseOrderItemEntity>();

    // Polica (#13): goods receipts and the stock model (batches, stock per pharmacy and batch, the stock log).
    // Mapping in Configurations/PurchaseOrders and Configurations/Stock.
    public DbSet<GoodsReceiptItemEntity> GoodsReceiptItems => Set<GoodsReceiptItemEntity>();
    public DbSet<BatchEntity> Batches => Set<BatchEntity>();
    public DbSet<StockItemEntity> StockItems => Set<StockItemEntity>();
    public DbSet<StockMovementEntity> StockMovements => Set<StockMovementEntity>();

    // Polica (#15): tables Dispenses and DispenseItems. Mapping in Configurations/Dispensing; the number sequence is
    // declared in DatabaseConfiguration.OnModelCreating.
    public DbSet<DispenseEntity> Dispenses => Set<DispenseEntity>();
    public DbSet<DispenseItemEntity> DispenseItems => Set<DispenseItemEntity>();

    // Polica (#16): table ExpiryAlerts, filled by the expiry alert job. Mapping in Configurations/Stock.
    public DbSet<ExpiryAlertEntity> ExpiryAlerts => Set<ExpiryAlertEntity>();

    // Polica (#18): table StockTransfers (transfers between pharmacies). Mapping in Configurations/Transfers.
    public DbSet<StockTransferEntity> StockTransfers => Set<StockTransferEntity>();

    // Polica (#20): table WriteOffs (write-offs with the manager's approval). Mapping in Configurations/WriteOffs.
    public DbSet<WriteOffEntity> WriteOffs => Set<WriteOffEntity>();

    private readonly TimeProvider _clock;
    public DatabaseContext(DbContextOptions<DatabaseContext> options, TimeProvider clock) : base(options)
    {
        _clock = clock;
    }
}
