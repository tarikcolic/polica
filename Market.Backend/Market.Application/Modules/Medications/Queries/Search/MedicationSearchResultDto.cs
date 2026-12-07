namespace Market.Application.Modules.Medications.Queries.Search;

/// <summary>
/// Polica (#10): one autocomplete option, e.g. "Paracetamol 500 mg (N02BE01)". The four fields issue #10 asks for.
/// </summary>
public sealed class MedicationSearchResultDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Strength { get; init; }
    public required string AtcCode { get; init; }
}
