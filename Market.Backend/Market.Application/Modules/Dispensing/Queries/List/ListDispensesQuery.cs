namespace Market.Application.Modules.Dispensing.Queries.List;

/// <summary>
/// Polica (#15): GET api/dispenses?dispensedFrom=2026-12-01&amp;dispensedTo=2026-12-31&amp;type=1&amp;paging.page=1. One page of
/// the dispense history, newest first.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional (null = not applied).
/// Scoping (like the stock overview, #14): a manager or pharmacist always sees only their own pharmacy; the
/// administrator sees the whole chain (read-only) and may narrow it with <see cref="PharmacyId"/>.
/// </remarks>
public sealed class ListDispensesQuery : BasePagedQuery<ListDispensesQueryDto>
{
    /// <summary>Optional: only this type (1 = Prescription, 2 = OverTheCounter).</summary>
    public DispenseType? Type { get; init; }

    /// <summary>Optional, administrator only: only this pharmacy. Ignored for a manager or pharmacist.</summary>
    public int? PharmacyId { get; init; }

    /// <summary>Optional: dispensed on this day or later (a calendar day in Sarajevo, "yyyy-MM-dd").</summary>
    public DateOnly? DispensedFrom { get; init; }

    /// <summary>Optional: dispensed on this day or earlier (inclusive).</summary>
    public DateOnly? DispensedTo { get; init; }
}
