namespace Market.Domain.Entities.PurchaseOrders;

/// <summary>
/// Polica (#12): one requested line of a purchase order, as the handler passes it to
/// <see cref="PurchaseOrderEntity.CreateDraft"/> and <see cref="PurchaseOrderEntity.UpdateDraft"/>:
/// "this medication, this many packs".
/// </summary>
/// <remarks>
/// A plain value (record struct), not an entity: it has no Id and is never saved. The entity turns it into a
/// <see cref="PurchaseOrderItemEntity"/> (new line) or uses it to update an existing line with the same medication.
/// Keeping the Domain method's input as a Domain type means the Domain layer does not depend on the Application's
/// command classes.
/// </remarks>
/// <param name="MedicationId">The ordered medication (FK to Medications).</param>
/// <param name="Quantity">Ordered quantity in PACKS, greater than 0.</param>
public readonly record struct PurchaseOrderLine(int MedicationId, int Quantity);
