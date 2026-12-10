using Market.Domain.Common;
using Market.Domain.Entities.CodeLists;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Stock;

namespace Market.Domain.Entities.WriteOffs;

/// <summary>
/// Polica (#20): a write-off (otpis): "take 6 packs of Paracetamol lot A123 off the shelf of AP-01, because they
/// expired". Step 7 of the main flow (#3): what happens to a batch that could neither be sold nor transferred in time.
/// A pharmacist or manager proposes it, the manager of the pharmacy approves or rejects it, and an approved write-off is
/// a LOSS valued at purchase cost (the loss report).
/// </summary>
/// <remarks>
/// Counted entity (C14 in the ER diagram). Design, the same as StockTransferEntity (#18): every property has a private
/// setter, and every change is a METHOD that checks the status first and throws <see cref="MarketDomainException"/>
/// (→ 409) when the transition is not allowed:
/// <list type="bullet">
/// <item><see cref="Propose"/> creates it (always Pending), with the quantity and note rules;</item>
/// <item><see cref="Approve"/> takes the packs off the shelf and freezes the cost (the loss);</item>
/// <item><see cref="Reject"/> refuses it with a required note.</item>
/// </list>
/// Where the pharmacy is: there is no PharmacyId column (as in the ER diagram); the pharmacy is the one of
/// <see cref="StockItem"/>, because a stock item IS "this batch in this pharmacy".
/// Who decided: <see cref="ApprovedAt"/> / <see cref="ApprovedById"/> record the manager's DECISION, approval or
/// rejection; <see cref="Status"/> says which (the same convention as StockTransfer, #18).
/// Expired and recalled batches CAN be written off (issue #20: "the main use case"); nothing about the batch is checked.
/// </remarks>
public class WriteOffEntity : BaseEntity
{
    /// <summary>For EF Core only (it materializes rows through it). Code creates write-offs with <see cref="Propose"/>.</summary>
    private WriteOffEntity() { }

    /// <summary>FK to the stock item the packs are written off from: one batch in one pharmacy. Never changes.</summary>
    public int StockItemId { get; private set; }

    /// <summary>Navigation to the stock item (→ pharmacy, → batch → medication).</summary>
    public StockItemEntity StockItem { get; private set; } = null!;

    /// <summary>Packs to write off. Greater than 0 (also a CHECK constraint).</summary>
    public int Quantity { get; private set; }

    /// <summary>FK to the reason from the code list (#6), e.g. "Istekao rok trajanja".</summary>
    public int WriteOffReasonId { get; private set; }

    /// <summary>Navigation to the reason (its name for the lists, RequiresNote for the note rule).</summary>
    public WriteOffReasonEntity WriteOffReason { get; private set; } = null!;

    /// <summary>
    /// Free text that explains the write-off, e.g. "Pakovanja oštećena pri istovaru". Required when the reason has
    /// RequiresNote (e.g. "Ostalo"), optional otherwise; null when empty.
    /// </summary>
    public string? Note { get; private set; }

    /// <summary>Current status. Changed only by the transition methods below.</summary>
    public WriteOffStatus Status { get; private set; }

    /// <summary>
    /// The stock item's average unit cost at the moment of APPROVAL, decimal(18,4); null while Pending or after a
    /// rejection. Loss of the write-off = <see cref="Quantity"/> × UnitCostSnapshot (see <see cref="Approve"/> for why it
    /// is taken at approval and not at the proposal).
    /// </summary>
    public decimal? UnitCostSnapshot { get; private set; }

    /// <summary>When it was proposed, UTC.</summary>
    public DateTime RequestedAt { get; private set; }

    /// <summary>FK to the pharmacist or manager who proposed it.</summary>
    public int RequestedById { get; private set; }

    /// <summary>Navigation to the proposer, for the "Predložio/la" column.</summary>
    public MarketUserEntity RequestedBy { get; private set; } = null!;

    /// <summary>When the manager decided (approved OR rejected), UTC; null while Pending. The loss report filters by it.</summary>
    public DateTime? ApprovedAt { get; private set; }

    /// <summary>FK to the manager who decided (approved OR rejected); null while Pending.</summary>
    public int? ApprovedById { get; private set; }

    /// <summary>Navigation to the deciding manager.</summary>
    public MarketUserEntity? ApprovedBy { get; private set; }

    /// <summary>Why the manager refused, e.g. "Pakovanja su ispravna". Required by <see cref="Reject"/>; null otherwise.</summary>
    public string? RejectionNote { get; private set; }

    /// <summary>
    /// SQL Server rowversion, the same mechanism as StockItem (#13) and StockTransfer (#18): EF Core adds
    /// "WHERE RowVersion = @original" to the UPDATE. It stops the same write-off from being decided twice at the same
    /// moment (e.g. approved in one browser tab and rejected in another): the second save gets
    /// DbUpdateConcurrencyException → 409 instead of overwriting the first decision.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// Creates a new write-off in status Pending (POST api/write-offs). Called by ProposeWriteOffCommandHandler after it
    /// has checked what needs the database (the stock item belongs to the user's pharmacy, the reason exists, how many
    /// packs other Pending write-offs already propose). Stock does NOT change: a proposal only asks.
    /// </summary>
    /// <param name="stockItem">The stock item to write off from (its Quantity is read).</param>
    /// <param name="reason">The reason from the code list (its RequiresNote decides whether the note is required).</param>
    /// <param name="quantity">Packs to write off.</param>
    /// <param name="note">Optional explanation; required when the reason requires it. Trimmed.</param>
    /// <param name="pendingQuantity">
    /// Packs of the same stock item in OTHER Pending write-offs. Issue #20: two pending proposals must not add up to more
    /// than the shelf holds, so these are not available again.
    /// </param>
    /// <param name="requestedById">The proposing user's Id.</param>
    /// <param name="requestedAtUtc">Now, UTC (TimeProvider in the handler; the Domain has no clock).</param>
    /// <exception cref="MarketDomainException">A rule of issue #20 is broken.</exception>
    public static WriteOffEntity Propose(
        StockItemEntity stockItem,
        WriteOffReasonEntity reason,
        int quantity,
        string? note,
        int pendingQuantity,
        int requestedById,
        DateTime requestedAtUtc)
    {
        if (quantity <= 0)
            throw new MarketDomainException("Količina za otpis mora biti veća od 0.");

        // Issue #20: Quantity <= StockItem.Quantity minus the quantities of other Pending write-offs.
        var available = AvailableQuantity(stockItem.Quantity, pendingQuantity);
        if (quantity > available)
        {
            throw new MarketDomainException(
                $"Za otpis je dostupno {available} pakovanja (na stanju {stockItem.Quantity}, " +
                $"već u prijedlozima na čekanju {pendingQuantity}); ne može se predložiti {quantity}.");
        }

        // Issue #20: a reason with RequiresNote needs a note ("Ostalo" alone explains nothing).
        var trimmedNote = note?.Trim();
        if (string.IsNullOrEmpty(trimmedNote))
        {
            if (reason.RequiresNote)
                throw new MarketDomainException($"Za razlog \"{reason.Name}\" napomena je obavezna.");

            trimmedNote = null;
        }
        else if (trimmedNote.Length > Constraints.NoteMaxLength)
        {
            throw new MarketDomainException($"Napomena može imati najviše {Constraints.NoteMaxLength} znakova.");
        }

        return new WriteOffEntity
        {
            StockItemId = stockItem.Id,
            StockItem = stockItem,
            WriteOffReasonId = reason.Id,
            WriteOffReason = reason,
            Quantity = quantity,
            Note = trimmedNote,
            Status = WriteOffStatus.Pending,
            RequestedAt = requestedAtUtc,
            RequestedById = requestedById
        };
    }

    /// <summary>
    /// Transition Pending → Approved: the manager confirms the loss. Takes the packs off the shelf
    /// (<see cref="StockItem"/>), freezes the cost in <see cref="UnitCostSnapshot"/> and records who decided and when.
    /// Called by ApproveWriteOffCommandHandler, which then writes the StockMovement (WriteOff).
    /// </summary>
    /// <remarks>
    /// The quantity is checked AGAIN (issue #20: "re-check quantity"): packs may have been dispensed, transferred or
    /// written off by another proposal since this one was made. Only the shelf counts here: the other Pending proposals
    /// are not decisions yet, so the one approved first gets the packs.
    /// Needs <see cref="StockItem"/> TRACKED: the decrement is saved together with this row, and the stock item's
    /// RowVersion catches a dispense or a shipment at the same moment (409, nothing saved).
    /// </remarks>
    /// <exception cref="MarketDomainException">Not Pending, or the shelf no longer has the packs.</exception>
    public void Approve(int userId, DateTime approvedAtUtc)
    {
        if (Status != WriteOffStatus.Pending)
            throw new MarketDomainException("Odobriti se može samo otpis koji čeka odluku (status Na čekanju).");

        if (Quantity > StockItem.Quantity)
        {
            throw new MarketDomainException(
                $"Na stanju je još samo {StockItem.Quantity} pakovanja, a otpis je za {Quantity} (dio je u međuvremenu " +
                "izdan, premješten ili otpisan). Odbijte ovaj prijedlog i predložite novi s manjom količinom.");
        }

        // Cost snapshot decision of #20: the price is taken HERE, at approval, not when the write-off was proposed. The
        // loss happens when the packs leave the shelf, which is now, and the average cost can change between the
        // proposal and the approval (a new receipt of the same lot recomputes it, #13). The value used must be the one
        // the stock is carried at when it is removed, or the stock value (#21) and the losses would not add up.
        UnitCostSnapshot = StockItem.AverageUnitCost;

        StockItem.WriteOff(Quantity);

        Status = WriteOffStatus.Approved;
        ApprovedAt = approvedAtUtc;
        ApprovedById = userId;
    }

    /// <summary>
    /// Transition Pending → Rejected: the manager refuses, with a required note (issue #20). The stock does not change.
    /// </summary>
    /// <exception cref="MarketDomainException">Not Pending, or the note is empty or too long.</exception>
    public void Reject(int userId, DateTime rejectedAtUtc, string? rejectionNote)
    {
        if (Status != WriteOffStatus.Pending)
            throw new MarketDomainException("Odbiti se može samo otpis koji čeka odluku (status Na čekanju).");

        var trimmed = rejectionNote?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            throw new MarketDomainException("Napomena o odbijanju je obavezna.");

        if (trimmed.Length > Constraints.RejectionNoteMaxLength)
            throw new MarketDomainException(
                $"Napomena o odbijanju može imati najviše {Constraints.RejectionNoteMaxLength} znakova.");

        RejectionNote = trimmed;
        Status = WriteOffStatus.Rejected;
        ApprovedAt = rejectedAtUtc;
        ApprovedById = userId;
    }

    /// <summary>
    /// Packs of a stock item that can still be proposed for a write-off: on the shelf minus what other Pending
    /// write-offs already propose. Never below 0 (a dispense after the proposals may have taken packs meanwhile).
    /// Example: 10 on the shelf, one pending proposal of 6 → 4 available for the next one.
    /// Used by <see cref="Propose"/> and by the propose dialog's source query, so the form's maximum and the rule agree.
    /// </summary>
    public static int AvailableQuantity(int stockQuantity, int pendingQuantity) =>
        Math.Max(0, stockQuantity - pendingQuantity);

    /// <summary>
    /// Loss in KM of an approved write-off: packs × the cost frozen at approval. Not rounded here (the product of an int
    /// and a decimal(18,4) is exact); the screens show it with 2 decimals, and the report's total is the SUM of the exact
    /// values, so rounding happens once, at display. The report query writes the same product inline (SQL).
    /// </summary>
    public static decimal Loss(int quantity, decimal unitCost) => quantity * unitCost;

    /// <summary>
    /// Single source of truth for the limits: EF configuration (column sizes), validators (400 errors) and the Angular
    /// forms (write-off-constraints.ts has the same numbers).
    /// </summary>
    public static class Constraints
    {
        public const int NoteMaxLength = 500;
        public const int RejectionNoteMaxLength = 500;
    }
}
