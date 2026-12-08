namespace Market.Application.Modules.PurchaseOrders.Queries.GetById;

/// <summary>
/// Polica (#12): one purchase order with its lines (master-detail). Used by the detail page (read-only view, actions)
/// and to fill the edit form of a draft.
/// </summary>
public sealed class GetPurchaseOrderByIdQueryDto
{
    public required int Id { get; init; }
    public required string Number { get; init; }
    public required PurchaseOrderStatus Status { get; init; }

    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar".</summary>
    public required string PharmacyName { get; init; }

    /// <summary>Fills the supplier dropdown of the edit form.</summary>
    public required int SupplierId { get; init; }

    public required string SupplierName { get; init; }

    /// <summary>"Firstname Lastname" of the manager who created the draft.</summary>
    public required string CreatedByName { get; init; }

    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>When it was sent (UTC); null for a draft.</summary>
    public required DateTime? OrderedAt { get; init; }

    public required DateOnly ExpectedAt { get; init; }
    public required string? Note { get; init; }

    /// <summary>The lines, in the order they were added.</summary>
    public required List<GetPurchaseOrderByIdQueryItemDto> Items { get; init; }

    /// <summary>
    /// Polica (#13): the goods receipt rows of this order, newest first; empty until something arrives. Filled by the
    /// handler with a second query (set, not init, for that reason).
    /// </summary>
    public List<GetPurchaseOrderByIdQueryReceiptDto> Receipts { get; set; } = [];
}

/// <summary>
/// Polica (#13): one goods receipt row shown on the order's detail page: which lot arrived, when, how much, at what
/// price and who received it.
/// </summary>
public sealed class GetPurchaseOrderByIdQueryReceiptDto
{
    public required int Id { get; init; }

    /// <summary>UTC.</summary>
    public required DateTime ReceivedAt { get; init; }

    public required string DeliveryNoteNumber { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string LotNumber { get; init; }
    public required DateOnly ExpiryDate { get; init; }
    public required int Quantity { get; init; }

    /// <summary>KM per pack.</summary>
    public required decimal UnitCost { get; init; }

    public required string ReceivedByName { get; init; }
}

/// <summary>
/// Polica (#12): one line of <see cref="GetPurchaseOrderByIdQueryDto"/>. Carries the medication's name, strength and
/// ATC code, so the page can show the line (and pre-fill the autocomplete of the edit form) without a second request.
/// </summary>
public sealed class GetPurchaseOrderByIdQueryItemDto
{
    public required int Id { get; init; }
    public required int MedicationId { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string AtcCode { get; init; }
    public required int OrderedQuantity { get; init; }

    /// <summary>0 until goods arrive (#13).</summary>
    public required int ReceivedQuantity { get; init; }
}
