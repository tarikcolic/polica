namespace Market.Application.Modules.WriteOffs.Queries.Losses;

/// <summary>
/// Polica (#20): GET api/write-offs/losses: the loss report. Approved write-offs in a range of months, optionally of one
/// pharmacy (administrator) and one reason, one page of rows plus the TOTAL loss in KM of all of them.
/// </summary>
/// <remarks>
/// Example: <c>GET api/write-offs/losses?fromMonth=2026-01-01&amp;toMonth=2026-12-01&amp;writeOffReasonId=1</c>.
/// The months are sent as dates; only the year and month count (the day is ignored), and both ends are inclusive:
/// January to December = the whole year. A write-off belongs to the month of its APPROVAL in Sarajevo time, because
/// that is when the loss happened (WriteOffEntity.Approve).
/// Not a BasePagedQuery: the answer is the page AND the totals (GetLossReportQueryDto).
/// </remarks>
public sealed class GetLossReportQuery : IRequest<GetLossReportQueryDto>
{
    /// <summary>First month (inclusive); null = 11 months before the current one (the last 12 months).</summary>
    public DateOnly? FromMonth { get; init; }

    /// <summary>Last month (inclusive); null = the current month.</summary>
    public DateOnly? ToMonth { get; init; }

    /// <summary>Administrator only: one pharmacy; null = the whole chain. A manager always sees their own pharmacy.</summary>
    public int? PharmacyId { get; init; }

    /// <summary>Only this reason; null = all reasons.</summary>
    public int? WriteOffReasonId { get; init; }

    /// <summary>Which page of rows (the totals always cover ALL rows of the filter).</summary>
    public PageRequest Paging { get; init; } = new();
}
