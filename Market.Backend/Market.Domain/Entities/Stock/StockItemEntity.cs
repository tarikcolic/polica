using Market.Domain.Common;
using Market.Domain.Entities.Pharmacies;

namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#13): the stock of ONE batch in ONE pharmacy (zaliha), e.g. "AP-01 has 40 packs of Paracetamol lot A123,
/// average cost 2.75 KM per pack".
/// </summary>
/// <remarks>
/// Counted entity (C9 in the ER diagram). Why one row per (pharmacy, batch) and not one per medication: two batches of
/// the same medication expire on different days, and FEFO (#15), the expiry alerts (#16), transfers (#18/#19) and
/// write-offs (#20) all need to know WHICH batch the packs are from. Unique (PharmacyId, BatchId) guarantees one row
/// per pair, so a second receipt of the same lot increases this row instead of creating a second one.
///
/// <see cref="Quantity"/> is changed only through methods (<see cref="Receive"/> in #13 and for an arriving transfer in
/// #19, <see cref="Dispense"/> in #15, <see cref="TransferOut"/> in #19, <see cref="WriteOff"/> in #20), and every change gets a
/// <see cref="StockMovementEntity"/> saved in the same SaveChangesAsync.
/// The database guards it twice: CHECK (Quantity &gt;= 0) and <see cref="RowVersion"/> (optimistic concurrency, used
/// from #15 on when two pharmacists dispense the same batch at the same time).
/// A stock item is never deleted; at 0 packs it simply stays with Quantity = 0 and keeps its history.
/// </remarks>
public class StockItemEntity : BaseEntity
{
    /// <summary>For EF Core only. Code creates stock items with <see cref="Create"/>.</summary>
    private StockItemEntity() { }

    /// <summary>FK to the pharmacy that holds the packs.</summary>
    public int PharmacyId { get; private set; }

    /// <summary>Navigation to the pharmacy.</summary>
    public PharmacyEntity Pharmacy { get; private set; } = null!;

    /// <summary>FK to the batch.</summary>
    public int BatchId { get; private set; }

    /// <summary>Navigation to the batch (lot number, expiry date, medication).</summary>
    public BatchEntity Batch { get; private set; } = null!;

    /// <summary>Packs on the shelf. Never negative (CHECK constraint, and the methods never subtract below 0).</summary>
    public int Quantity { get; private set; }

    /// <summary>
    /// Weighted average purchase cost per pack in KM, decimal(18,4). Recomputed by <see cref="Receive"/> (a goods
    /// receipt, #13, or an arriving transfer at the source's cost, #19) with <see cref="StockCost.WeightedAverage"/>.
    /// Values the stock and the write-off losses.
    /// </summary>
    public decimal AverageUnitCost { get; private set; }

    /// <summary>
    /// Optional place in the pharmacy, e.g. "Regal B3". Not set by the goods receipt (not part of its input); set
    /// afterwards from the stock overview (#14) with <see cref="SetShelfLocation"/>.
    /// </summary>
    public string? ShelfLocation { get; private set; }

    /// <summary>
    /// SQL Server rowversion: the database changes it on every UPDATE of the row. EF Core adds
    /// "WHERE RowVersion = @original" to the UPDATE; if someone else changed the row in the meantime, no row matches and
    /// EF throws DbUpdateConcurrencyException (→ 409) instead of silently overwriting the other change.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// A new, empty stock item for a pharmacy and a batch (Quantity 0). The caller then calls <see cref="Receive"/>.
    /// The batch is passed as an object because it may be new itself (not saved, Id still 0): EF Core fills BatchId
    /// from the navigation when both are saved together.
    /// </summary>
    public static StockItemEntity Create(int pharmacyId, BatchEntity batch) => new()
    {
        PharmacyId = pharmacyId,
        Batch = batch,
        BatchId = batch.Id,
        Quantity = 0,
        AverageUnitCost = 0m
    };

    /// <summary>
    /// Adds received packs: recomputes the weighted average cost FIRST (it needs the old quantity), then raises the
    /// quantity. Issue #13: "StockItem exists → increase it and recompute AverageUnitCost".
    /// </summary>
    /// <exception cref="MarketDomainException">Quantity or unit cost not positive.</exception>
    public void Receive(int quantity, decimal unitCost)
    {
        if (quantity <= 0)
            throw new MarketDomainException("Zaprimljena količina mora biti veća od 0.");

        if (unitCost <= 0)
            throw new MarketDomainException("Nabavna cijena mora biti veća od 0.");

        AverageUnitCost = StockCost.WeightedAverage(Quantity, AverageUnitCost, quantity, unitCost);
        Quantity += quantity;
    }

    /// <summary>
    /// Polica (#15): takes dispensed packs off the shelf. Called only by DispenseEntity.AddItem, once per batch the FEFO
    /// allocator chose, so every decrement belongs to a DispenseItem (and its StockMovement).
    /// </summary>
    /// <remarks>
    /// <see cref="AverageUnitCost"/> does NOT change: the packs that stay were bought at the same average, taking some
    /// away does not make the rest cheaper or dearer. (Only an arrival of packs at another price moves the average.)
    /// Three guards against negative stock, from the friendliest to the last line of defense:
    /// <list type="number">
    /// <item>the allocator never allocates more than a batch has, and the handler rejects a short request with a 400;</item>
    /// <item>this method refuses to go below 0 (the data in memory is wrong somehow → 409, nothing saved);</item>
    /// <item>the database: <see cref="RowVersion"/> detects that another dispense changed the row meanwhile (409), and
    /// CHECK (Quantity &gt;= 0) refuses a negative value in any case.</item>
    /// </list>
    /// </remarks>
    /// <exception cref="MarketDomainException">Quantity not positive, or more than the packs on the shelf.</exception>
    public void Dispense(int quantity)
    {
        if (quantity <= 0)
            throw new MarketDomainException("Izdana količina mora biti veća od 0.");

        if (quantity > Quantity)
            throw new MarketDomainException(
                $"Na stanju serije je {Quantity} pakovanja; ne može se izdati {quantity}.");

        Quantity -= quantity;
    }

    /// <summary>
    /// Polica (#19): takes the packs of a SHIPPED transfer off the shelf of the source pharmacy. Called only by
    /// StockTransferEntity.Ship, which writes the StockMovement (TransferOut) for it in the same SaveChangesAsync.
    /// </summary>
    /// <remarks>
    /// The same as <see cref="Dispense"/>, only with its own messages: <see cref="AverageUnitCost"/> does not change
    /// (taking packs away does not make the rest cheaper or dearer), and the method never goes below 0. The arriving
    /// side uses <see cref="Receive"/>, because for the destination a transfer is a receipt at the source's cost.
    /// Ship checks the quantity first with a message for the user; the check here is the stock item's own last guard
    /// (then RowVersion and CHECK (Quantity &gt;= 0) in the database).
    /// </remarks>
    /// <exception cref="MarketDomainException">Quantity not positive, or more than the packs on the shelf.</exception>
    public void TransferOut(int quantity)
    {
        if (quantity <= 0)
            throw new MarketDomainException("Otpremljena količina mora biti veća od 0.");

        if (quantity > Quantity)
            throw new MarketDomainException(
                $"Na stanju serije je {Quantity} pakovanja; ne može se otpremiti {quantity}.");

        Quantity -= quantity;
    }

    /// <summary>
    /// Polica (#20): takes the packs of an APPROVED write-off off the shelf. Called only by WriteOffEntity.Approve, which
    /// freezes the cost first; ApproveWriteOffCommandHandler writes the StockMovement (WriteOff) in the same save.
    /// </summary>
    /// <remarks>
    /// Like <see cref="Dispense"/> and <see cref="TransferOut"/>: <see cref="AverageUnitCost"/> does not change, and the
    /// method never goes below 0 (then RowVersion and CHECK (Quantity &gt;= 0) in the database).
    /// </remarks>
    /// <exception cref="MarketDomainException">Quantity not positive, or more than the packs on the shelf.</exception>
    public void WriteOff(int quantity)
    {
        if (quantity <= 0)
            throw new MarketDomainException("Otpisana količina mora biti veća od 0.");

        if (quantity > Quantity)
            throw new MarketDomainException(
                $"Na stanju serije je {Quantity} pakovanja; ne može se otpisati {quantity}.");

        Quantity -= quantity;
    }

    /// <summary>
    /// Polica (#14): sets or clears where the packs are kept, e.g. "Regal B3" (the "Uredi lokaciju" dialog of the stock
    /// overview). Trimmed; null, empty or only spaces clears it (stored as NULL, shown as "—").
    /// </summary>
    /// <remarks>
    /// Only the location changes: quantity and cost are untouched, so no StockMovement is written (a movement records a
    /// change in packs). The UPDATE still changes <see cref="RowVersion"/>, so if a dispense (#15) changed this row
    /// between loading and saving, EF answers with a concurrency conflict (409) instead of overwriting it.
    /// The validator (UpdateShelfLocationCommandValidator) gives the readable 400 for a too long text first; the check
    /// here is the entity's own last guard.
    /// </remarks>
    /// <exception cref="MarketDomainException">Longer than <see cref="Constraints.ShelfLocationMaxLength"/>.</exception>
    public void SetShelfLocation(string? shelfLocation)
    {
        var trimmed = shelfLocation?.Trim();

        if (trimmed is { Length: > Constraints.ShelfLocationMaxLength })
            throw new MarketDomainException(
                $"Lokacija na polici može imati najviše {Constraints.ShelfLocationMaxLength} znakova.");

        ShelfLocation = string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>Limits shared by the EF configuration and the validators.</summary>
    public static class Constraints
    {
        public const int ShelfLocationMaxLength = 50;
    }
}
