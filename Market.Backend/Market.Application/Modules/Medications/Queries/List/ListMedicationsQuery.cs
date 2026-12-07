namespace Market.Application.Modules.Medications.Queries.List;

/// <summary>
/// Polica (#10): GET api/medications?search=N02&amp;dosageFormId=1&amp;manufacturerId=2&amp;prescriptionOnly=true
/// &amp;isActive=true&amp;sortBy=AtcCode&amp;sortDescending=false&amp;paging.page=1&amp;paging.pageSize=10.
/// One page of the medication catalog; every role may read it.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional: a filter that is not sent (null) is not applied.
/// </remarks>
public sealed class ListMedicationsQuery : BasePagedQuery<ListMedicationsQueryDto>
{
    /// <summary>
    /// Optional search text: matches when the NAME CONTAINS it ("parac" → Paracetamol) or the ATC code STARTS WITH it
    /// ("N02" → every analgesic). Starts-with for ATC on purpose: the code is a hierarchy read from left to right,
    /// so a prefix means "this group"; "02B" in the middle of a code means nothing.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>Optional: only this dosage form.</summary>
    public int? DosageFormId { get; init; }

    /// <summary>Optional: only this manufacturer.</summary>
    public int? ManufacturerId { get; init; }

    /// <summary>Optional: true = only prescription medications, false = only OTC, null = all.</summary>
    public bool? PrescriptionOnly { get; init; }

    /// <summary>Optional: true = only active, false = only inactive, null = all.</summary>
    public bool? IsActive { get; init; }

    /// <summary>Sort column; Name when not sent.</summary>
    public MedicationSortBy SortBy { get; init; } = MedicationSortBy.Name;

    /// <summary>true = Z→A / descending; false (default) = A→Z.</summary>
    public bool SortDescending { get; init; }
}
