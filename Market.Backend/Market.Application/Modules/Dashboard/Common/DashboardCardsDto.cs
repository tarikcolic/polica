namespace Market.Application.Modules.Dashboard.Common;

/// <summary>
/// Polica (#21): the figure cards that BOTH dashboards show (issue #21: "Manager: same cards scoped to the pharmacy").
/// For the chain dashboard they cover every pharmacy, for the pharmacy dashboard only the manager's own.
/// </summary>
/// <remarks>
/// "Batches" are stock items with packs (one batch in one pharmacy), exactly the rows the stock overview lists (#14), so
/// a card's number equals the number of rows of the list it links to. The same lot in two pharmacies counts twice.
/// The alert levels use the thresholds from Settings (#11) and the same date ranges as the stock overview's level
/// filter (ExpiryAlertRules.GetExpiryRange).
/// </remarks>
public sealed class DashboardCardsDto
{
    /// <summary>Σ Quantity × AverageUnitCost of all stock (KM). The most important figure: the first card, top-left.</summary>
    public required decimal StockValue { get; init; }

    /// <summary>Stock items with packs at the First level (e.g. 31–90 days left).</summary>
    public required int FirstLevelBatchCount { get; init; }

    /// <summary>Stock items with packs at the Second level (e.g. 1–30 days left).</summary>
    public required int SecondLevelBatchCount { get; init; }

    /// <summary>Σ Quantity × AverageUnitCost of EXPIRED stock (expiry day today or earlier), KM: the loss still on the shelf.</summary>
    public required decimal ExpiredStockValue { get; init; }

    /// <summary>Stock items with packs that have expired (the rows of the "Istekla" filter).</summary>
    public required int ExpiredBatchCount { get; init; }

    /// <summary>Purchase orders sent to the supplier and not fully received yet (Sent or PartiallyReceived).</summary>
    public required int OpenPurchaseOrderCount { get; init; }

    /// <summary>Transfers that have started and not ended: Requested, Approved or Shipped (from or to the pharmacy).</summary>
    public required int TransfersInProgressCount { get; init; }
}
