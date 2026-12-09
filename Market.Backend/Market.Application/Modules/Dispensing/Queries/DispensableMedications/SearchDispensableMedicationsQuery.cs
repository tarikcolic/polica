using Market.Application.Modules.Medications.Queries.Search;

namespace Market.Application.Modules.Dispensing.Queries.DispensableMedications;

/// <summary>
/// Polica (#15): GET api/dispenses/medications?q=parac&amp;limit=10. The autocomplete of a dispense line: medications that
/// the user's pharmacy can dispense RIGHT NOW, with the available quantity.
/// </summary>
/// <remarks>
/// Different from the catalog search (api/medications/search, #10), which offers every active medication: a pharmacist
/// at the counter needs only what is on the shelf, and the number of usable packs to show next to the line (issue #15:
/// "medications with available (non-expired, non-recalled) quantity in my pharmacy").
/// The same q / limit rules as the catalog search (the limits are reused from <see cref="SearchMedicationsQuery"/>).
/// </remarks>
public sealed class SearchDispensableMedicationsQuery : IRequest<List<DispensableMedicationDto>>
{
    /// <summary>Required: the name contains it, or the ATC code starts with it.</summary>
    public string Q { get; init; } = string.Empty;

    /// <summary>How many options to return, 1 to 50 (default 10).</summary>
    public int Limit { get; init; } = SearchMedicationsQuery.DefaultLimit;
}
