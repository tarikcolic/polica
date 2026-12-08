namespace Market.Application.Modules.PurchaseOrders.Common;

/// <summary>
/// Polica (#12): the fields that CreatePurchaseOrderCommand and UpdatePurchaseOrderCommand have in common: the header
/// (supplier, expected date, note) and the lines.
/// </summary>
/// <remarks>
/// Same idea as ISupplierFields (#9): <see cref="PurchaseOrderFieldsValidator"/> validates this interface once, both
/// command validators pull it in with Include(...), and <see cref="PurchaseOrderRuleChecks.FindDraftProblemsAsync"/>
/// checks the database rules for both handlers.
/// </remarks>
public interface IPurchaseOrderFields
{
    /// <summary>Must be an existing, active supplier (handler).</summary>
    int SupplierId { get; }

    /// <summary>
    /// Expected delivery day, "yyyy-MM-dd" in JSON. Nullable only so that a missing date gives a readable field error
    /// ("obavezan") instead of a JSON error; the validator requires it, so handlers may use .Value.
    /// </summary>
    DateOnly? ExpectedAt { get; }

    /// <summary>Optional, max 500 characters.</summary>
    string? Note { get; }

    /// <summary>1 to 100 lines, each with a different medication.</summary>
    List<PurchaseOrderItemInput> Items { get; }
}
