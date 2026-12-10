namespace Market.Application.Modules.WriteOffs.Queries.Losses;

/// <summary>
/// Polica (#20): the answer of the loss report: one page of approved write-offs and the totals of the WHOLE filter
/// (not only of the page), plus the month range that was actually used (the defaults filled in).
/// </summary>
public sealed class GetLossReportQueryDto
{
    /// <summary>The rows of the requested page, newest approval first.</summary>
    public required PageResult<LossReportRowDto> Rows { get; init; }

    /// <summary>Sum of Quantity × UnitCostSnapshot over all rows of the filter, in KM (exact; the screen rounds it).</summary>
    public required decimal TotalLoss { get; init; }

    /// <summary>Sum of the written-off packs over all rows of the filter.</summary>
    public required int TotalQuantity { get; init; }

    /// <summary>The first month used (day 1), so the screen can show the default range it got.</summary>
    public required DateOnly FromMonth { get; init; }

    /// <summary>The last month used (day 1).</summary>
    public required DateOnly ToMonth { get; init; }
}

/// <summary>Polica (#20): one approved write-off in the loss report.</summary>
public sealed class LossReportRowDto
{
    public required int Id { get; init; }

    /// <summary>When the manager approved it (UTC): the moment of the loss.</summary>
    public required DateTime ApprovedAt { get; init; }

    public required string PharmacyName { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string LotNumber { get; init; }
    public required DateOnly ExpiryDate { get; init; }
    public required string ReasonName { get; init; }
    public required string? Note { get; init; }
    public required int Quantity { get; init; }

    /// <summary>The cost per pack frozen at approval (KM).</summary>
    public required decimal UnitCost { get; init; }

    /// <summary>Quantity × UnitCost (KM).</summary>
    public required decimal Loss { get; init; }

    public required string RequestedByName { get; init; }
    public required string ApprovedByName { get; init; }
}
