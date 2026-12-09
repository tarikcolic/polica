namespace Market.Application.Modules.Dispensing.Common;

/// <summary>
/// Polica (#15): one requested line, e.g. <c>{ "medicationId": 3, "quantity": 2 }</c> = "2 packs of Paracetamol".
/// Used by the create command and by the allocation preview (the same body, see <see cref="IDispenseLines"/>).
/// </summary>
/// <remarks>
/// There is no batch / lot in the input on purpose (issue #15: "the user never picks a batch; the allocator does").
/// The FEFO allocator (Domain) turns one line into one or more rows, one per batch it uses.
/// </remarks>
public sealed class DispenseLineInput
{
    /// <summary>An active medication (#10) with usable stock in the pharmacy; picked in the form's autocomplete.</summary>
    public required int MedicationId { get; init; }

    /// <summary>Packs (the stock unit everywhere in Polica): 1 to 1000.</summary>
    public required int Quantity { get; init; }
}
