using Market.Application.Modules.Dashboard.Common;

namespace Market.Application.Modules.Dashboard.Queries.Chain;

/// <summary>
/// Polica (#21): everything the chain dashboard shows, in ONE response (issue #21: "one query handler per dashboard
/// returning one DTO"), so the page makes one request.
/// </summary>
public sealed class GetChainDashboardQueryDto
{
    /// <summary>The figure cards of the whole chain.</summary>
    public required DashboardCardsDto Cards { get; init; }

    /// <summary>12 months, oldest first, the current month last; months without write-offs have Loss 0.</summary>
    public required List<MonthlyLossDto> LossByMonth { get; init; }

    /// <summary>Sum of the loss of the current month in all pharmacies (KM); equals the last bar of the chart.</summary>
    public required decimal LossThisMonth { get; init; }

    /// <summary>One row per pharmacy, by code.</summary>
    public required List<ChainDashboardPharmacyRowDto> Pharmacies { get; init; }
}

/// <summary>Polica (#21): one row of the chain dashboard's pharmacy table.</summary>
public sealed class ChainDashboardPharmacyRowDto
{
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar".</summary>
    public required string PharmacyName { get; init; }

    /// <summary>A deactivated pharmacy (#7) is still listed while it has stock; the table greys it out.</summary>
    public required bool IsActive { get; init; }

    /// <summary>Σ Quantity × AverageUnitCost of the pharmacy's stock (KM).</summary>
    public required decimal StockValue { get; init; }

    /// <summary>Loss of the write-offs approved this (Sarajevo) month in the pharmacy (KM).</summary>
    public required decimal LossThisMonth { get; init; }
}
