namespace Market.Application.Abstractions;

// Application layer
public interface IAppDbContext
{
    DbSet<MarketUserEntity> Users { get; }
    DbSet<RefreshTokenEntity> RefreshTokens { get; }
    DbSet<PasswordResetTokenEntity> PasswordResetTokens { get; }

    // Polica (#6): code lists maintained by the chain administrator. Handlers in the Application layer
    // see only this interface, so every table a handler queries needs a DbSet here as well as in
    // DatabaseContext (Infrastructure), which implements it.
    DbSet<ManufacturerEntity> Manufacturers { get; }
    DbSet<DosageFormEntity> DosageForms { get; }
    DbSet<WriteOffReasonEntity> WriteOffReasons { get; }

    // Polica (#7): cities (lookup for pharmacies, later suppliers in #9) and the pharmacies of the chain.
    DbSet<CityEntity> Cities { get; }
    DbSet<PharmacyEntity> Pharmacies { get; }

    // Polica (#9): suppliers the chain orders from (purchase orders in #12).
    DbSet<SupplierEntity> Suppliers { get; }

    // Polica (#10): the medication catalog.
    DbSet<MedicationEntity> Medications { get; }

    // Polica (#11): the one row of business settings. Handlers read it through IAppSettingsService.
    DbSet<AppSettingsEntity> AppSettings { get; }

    // Polica (#12): purchase orders and their lines. Lines are normally reached through order.Items (Include);
    // the DbSet is there for queries over lines alone (e.g. the goods receipt in #13).
    DbSet<PurchaseOrderEntity> PurchaseOrders { get; }
    DbSet<PurchaseOrderItemEntity> PurchaseOrderItems { get; }

    // Polica (#13): goods receipt rows, batches, stock per pharmacy and batch, and the stock log.
    DbSet<GoodsReceiptItemEntity> GoodsReceiptItems { get; }
    DbSet<BatchEntity> Batches { get; }
    DbSet<StockItemEntity> StockItems { get; }
    DbSet<StockMovementEntity> StockMovements { get; }

    // Polica (#15): dispenses and their rows (one row per batch the FEFO allocator used). Rows are normally reached
    // through dispense.Items; the DbSet is there for queries over rows alone (e.g. the detail page's projection).
    DbSet<DispenseEntity> Dispenses { get; }
    DbSet<DispenseItemEntity> DispenseItems { get; }

    // Polica (#16): expiry alerts raised by the daily job (one per stock item and level).
    DbSet<ExpiryAlertEntity> ExpiryAlerts { get; }

    // Polica (#18): transfers of packs of one batch between pharmacies (request and decision in #18, ship/receive in #19).
    DbSet<StockTransferEntity> StockTransfers { get; }

    // Polica (#20): write-offs (proposal, the manager's decision; the approved ones are the losses).
    DbSet<WriteOffEntity> WriteOffs { get; }

    Task<int> SaveChangesAsync(CancellationToken ct);
}
