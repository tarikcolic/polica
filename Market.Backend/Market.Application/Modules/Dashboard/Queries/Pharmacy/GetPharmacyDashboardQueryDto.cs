using Market.Application.Modules.Dashboard.Common;
using Market.Application.Modules.Stock.Queries.LowStock;

namespace Market.Application.Modules.Dashboard.Queries.Pharmacy;

/// <summary>
/// Polica (#21): everything the pharmacy dashboard shows, in ONE response.
/// </summary>
public sealed class GetPharmacyDashboardQueryDto
{
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar", for the page title.</summary>
    public required string PharmacyName { get; init; }

    /// <summary>The figure cards of this pharmacy only.</summary>
    public required DashboardCardsDto Cards { get; init; }

    /// <summary>What waits for this manager or this pharmacy.</summary>
    public required PharmacyToDoDto ToDo { get; init; }

    /// <summary>How many medications are below their MinStockLevel here (the low stock list, #14).</summary>
    public required int LowStockCount { get; init; }

    /// <summary>The (at most) five biggest shortages, the same rows as the top of the low stock list.</summary>
    public required List<ListLowStockQueryDto> LowStockTop { get; init; }
}

/// <summary>
/// Polica (#21): the to-do panel (issue #21: "write-offs waiting for my approval, transfers waiting for my approval,
/// incoming shipments, POs waiting for receipt"). Each number links to the filtered list where the work is done.
/// </summary>
public sealed class PharmacyToDoDto
{
    /// <summary>Write-offs of this pharmacy in status Pending (#20): the manager approves or rejects them.</summary>
    public required int PendingWriteOffCount { get; init; }

    /// <summary>Transfers TO this pharmacy in status Requested (#18): the manager approves or rejects them.</summary>
    public required int TransfersAwaitingApprovalCount { get; init; }

    /// <summary>Transfers TO this pharmacy in status Shipped (#19): in transit, to be received.</summary>
    public required int IncomingShipmentCount { get; init; }

    /// <summary>Purchase orders of this pharmacy in status Sent or PartiallyReceived (#12, #13): goods to receive.</summary>
    public required int PurchaseOrdersAwaitingReceiptCount { get; init; }
}
