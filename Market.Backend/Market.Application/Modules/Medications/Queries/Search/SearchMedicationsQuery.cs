namespace Market.Application.Modules.Medications.Queries.Search;

/// <summary>
/// Polica (#10): GET api/medications/search?q=parac&amp;limit=10. The lightweight search behind the medication
/// autocompletes: a purchase order line (#12), dispensing (#15).
/// </summary>
/// <remarks>
/// Different from the catalog list on purpose: no paging, no total count, no filters, only ACTIVE medications and only
/// the four fields an autocomplete option shows. It runs on every pause in typing, so it must be cheap.
/// </remarks>
public sealed class SearchMedicationsQuery : IRequest<List<MedicationSearchResultDto>>
{
    /// <summary>Default number of options when the client does not send "limit".</summary>
    public const int DefaultLimit = 10;

    /// <summary>Upper bound for "limit": an autocomplete list longer than this is not readable anyway.</summary>
    public const int MaxLimit = 50;

    /// <summary>
    /// Required text from the autocomplete field ("q" in the URL): name contains it, or ATC code starts with it
    /// (the same rule as the catalog search).
    /// </summary>
    public string Q { get; init; } = string.Empty;

    /// <summary>How many options to return, 1 to <see cref="MaxLimit"/>.</summary>
    public int Limit { get; init; } = DefaultLimit;
}
