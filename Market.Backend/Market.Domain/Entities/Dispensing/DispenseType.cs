namespace Market.Domain.Entities.Dispensing;

/// <summary>
/// Polica (#15): how a medication was dispensed (izdavanje): on a doctor's prescription, or over the counter.
/// </summary>
/// <remarks>
/// The type drives two rules of issue #15:
/// <list type="bullet">
/// <item><see cref="Prescription"/> → a PrescriptionNumber is required (validator, DispenseEntity.Create, and a CHECK
/// constraint in the database);</item>
/// <item>a medication with IsPrescriptionOnly (#10) can be dispensed ONLY with <see cref="Prescription"/>
/// (CreateDispenseCommandHandler, and the Angular form before the request is sent).</item>
/// </list>
/// Stored as an int column and sent over JSON as a number (no JsonStringEnumConverter in the API), like
/// PurchaseOrderStatus. The explicit values keep the numbers stable; the Angular enum (dispenses-api.model.ts) and the
/// CHECK constraint (DispenseEntityConfiguration: "[Type] &lt;&gt; 1 OR ...") use the same numbers.
/// </remarks>
public enum DispenseType
{
    /// <summary>Na recept: a prescription number is required; prescription-only medications are allowed.</summary>
    Prescription = 1,

    /// <summary>Bez recepta (OTC, "over the counter"): only medications that do not need a prescription.</summary>
    OverTheCounter = 2
}
