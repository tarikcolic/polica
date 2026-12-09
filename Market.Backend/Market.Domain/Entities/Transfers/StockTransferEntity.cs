using Market.Domain.Common;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Pharmacies;
using Market.Domain.Entities.Stock;

namespace Market.Domain.Entities.Transfers;

/// <summary>
/// Polica (#18): a transfer (transfer između apoteka): "move 12 packs of Paracetamol lot A123 from AP-01 to AP-03,
/// because AP-03 sells it faster". Step 6 of the main flow (#3): the answer to an expiry alert (#16), usually after
/// looking at the destination suggestion (#17).
/// </summary>
/// <remarks>
/// Counted entity (C13 in the ER diagram). Part 1 of 2: this issue covers the request and the destination's decision;
/// shipping and receipt (the moment the stock really moves) come in #19.
///
/// Design, the same as PurchaseOrderEntity (#12): every property has a private setter, and every change is a METHOD that
/// checks the status first and throws <see cref="MarketDomainException"/> (→ 409) when the transition is not allowed:
/// <list type="bullet">
/// <item><see cref="Request"/> creates it (always Requested), with the rules about the batch and the quantity;</item>
/// <item><see cref="Approve"/> and <see cref="Reject"/> are the destination manager's decision;</item>
/// <item><see cref="Cancel"/> is the source withdrawing it before shipping.</item>
/// </list>
/// So no handler can write <c>transfer.Status = StockTransferStatus.Approved</c>, and the unit tests
/// (StockTransferStatusUnitTests) check every transition without a database.
///
/// Where the source pharmacy is: there is no FromPharmacyId column (as in the ER diagram); the source is the pharmacy
/// of <see cref="FromStockItem"/>, because a stock item IS "this batch in this pharmacy". One fact, stored once.
///
/// Who decided: there are no Rejected* columns. <see cref="ApprovedAt"/> / <see cref="ApprovedById"/> record the
/// destination manager's DECISION, whether it was an approval or a rejection; <see cref="Status"/> says which, and a
/// rejection also has its <see cref="RejectionNote"/>. (Decision for #18: the column list of the issue and the ER
/// diagram stay as they are.)
///
/// Stock is NOT changed here (acceptance criterion of #18): requesting or approving only promises packs. They leave the
/// source at Ship and arrive at Receive (#19), each with its StockMovement.
/// </remarks>
public class StockTransferEntity : BaseEntity
{
    /// <summary>For EF Core only (it materializes rows through it). Code creates transfers with <see cref="Request"/>.</summary>
    private StockTransferEntity() { }

    /// <summary>
    /// FK to the stock item the packs come from: one batch in the SOURCE pharmacy. Its PharmacyId is the source
    /// pharmacy, its Batch the lot and expiry date. Never changes.
    /// </summary>
    public int FromStockItemId { get; private set; }

    /// <summary>Navigation to the source stock item (→ pharmacy, → batch → medication).</summary>
    public StockItemEntity FromStockItem { get; private set; } = null!;

    /// <summary>FK to the destination pharmacy. Active and different from the source when requested.</summary>
    public int ToPharmacyId { get; private set; }

    /// <summary>Navigation to the destination pharmacy, used in projections (x.ToPharmacy.Name).</summary>
    public PharmacyEntity ToPharmacy { get; private set; } = null!;

    /// <summary>Packs to move. Greater than 0 (also a CHECK constraint) and at most what the batch had available.</summary>
    public int Quantity { get; private set; }

    /// <summary>Current status. Changed only by the transition methods below.</summary>
    public StockTransferStatus Status { get; private set; }

    /// <summary>Why the source wants to move the packs, e.g. "Rok ističe za 25 dana, AP-03 ga brže prodaje". Required.</summary>
    public string Reason { get; private set; } = string.Empty;

    /// <summary>
    /// The source's average unit cost at the moment of shipping, decimal(18,4). null until then: it is taken at Ship in
    /// #19 (the cost on the day the packs leave, not on the day someone asked), and the destination uses it to recompute
    /// its own weighted average at Receive.
    /// </summary>
    public decimal? UnitCostSnapshot { get; private set; }

    /// <summary>When the source manager requested it, UTC.</summary>
    public DateTime RequestedAt { get; private set; }

    /// <summary>FK to the source manager who requested it.</summary>
    public int RequestedById { get; private set; }

    /// <summary>Navigation to the requester, for the "Zatražio/la" column.</summary>
    public MarketUserEntity RequestedBy { get; private set; } = null!;

    /// <summary>When the destination manager decided (approved OR rejected), UTC; null while Requested or cancelled before a decision.</summary>
    public DateTime? ApprovedAt { get; private set; }

    /// <summary>FK to the destination manager who decided (approved OR rejected); null = no decision yet.</summary>
    public int? ApprovedById { get; private set; }

    /// <summary>Navigation to the deciding manager.</summary>
    public MarketUserEntity? ApprovedBy { get; private set; }

    /// <summary>Why the destination refused, e.g. "Imamo dovoljno zalihe". Required by <see cref="Reject"/>; null otherwise.</summary>
    public string? RejectionNote { get; private set; }

    /// <summary>When the packs left the source (#19), UTC; null until then.</summary>
    public DateTime? ShippedAt { get; private set; }

    /// <summary>FK to the user who shipped them (#19).</summary>
    public int? ShippedById { get; private set; }

    /// <summary>Navigation to the user who shipped them (#19).</summary>
    public MarketUserEntity? ShippedBy { get; private set; }

    /// <summary>When the packs arrived in the destination (#19), UTC; null until then.</summary>
    public DateTime? ReceivedAt { get; private set; }

    /// <summary>FK to the user who received them (#19).</summary>
    public int? ReceivedById { get; private set; }

    /// <summary>Navigation to the user who received them (#19).</summary>
    public MarketUserEntity? ReceivedBy { get; private set; }

    /// <summary>
    /// SQL Server rowversion, the same mechanism as StockItem (#13): the database changes it on every UPDATE, and EF Core
    /// adds "WHERE RowVersion = @original" to the UPDATE. Why a transfer needs it: two managers act on the SAME row from
    /// two browsers, e.g. the source cancels while the destination approves. Both load "Requested", both methods allow
    /// their transition; without this token the second save would silently overwrite the first (an approved transfer
    /// that the source believes is cancelled). With it, the second save gets DbUpdateConcurrencyException → 409.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// Creates a new transfer in status Requested (POST api/transfers). Called by RequestStockTransferCommandHandler after
    /// it has checked what needs the database (the stock item belongs to the manager's pharmacy, the destination exists
    /// and is active, how many packs are already in other open transfers).
    /// </summary>
    /// <param name="from">The source stock item, WITH its Batch loaded (expiry date and recall flag are checked).</param>
    /// <param name="toPharmacyId">The destination pharmacy.</param>
    /// <param name="quantity">Packs to move.</param>
    /// <param name="reason">Why; trimmed, required.</param>
    /// <param name="openTransferQuantity">
    /// Packs of the same stock item already promised in OTHER open transfers (Requested or Approved). They are still on
    /// the shelf (stock moves only at Ship, #19), but they are already promised, so they are not available again.
    /// </param>
    /// <param name="requestedById">The source manager's user Id.</param>
    /// <param name="requestedAtUtc">Now, UTC (TimeProvider in the handler; the Domain has no clock).</param>
    /// <param name="today">Today in Sarajevo, for the expiry rule.</param>
    /// <exception cref="MarketDomainException">A rule of issue #18 is broken.</exception>
    public static StockTransferEntity Request(
        StockItemEntity from,
        int toPharmacyId,
        int quantity,
        string reason,
        int openTransferQuantity,
        int requestedById,
        DateTime requestedAtUtc,
        DateOnly today)
    {
        // Issue #18: quantity > 0 and <= the available quantity of the stock item.
        if (quantity <= 0)
            throw new MarketDomainException("Količina za transfer mora biti veća od 0.");

        var available = AvailableQuantity(from.Quantity, openTransferQuantity);
        if (quantity > available)
        {
            throw new MarketDomainException(
                $"Za transfer je dostupno {available} pakovanja (na stanju {from.Quantity}, " +
                $"već u otvorenim transferima {openTransferQuantity}); ne može se tražiti {quantity}.");
        }

        // Issue #18: the batch is not expired and not recalled. Nobody can sell an expired or recalled pack, so moving it
        // only moves the problem; such a batch is written off instead (#20).
        EnsureBatchCanBeMoved(from.Batch, today);

        // Issue #18: the destination is different from the source (moving packs to the same pharmacy changes nothing).
        if (toPharmacyId == from.PharmacyId)
            throw new MarketDomainException("Odredišna apoteka mora biti različita od izvorne.");

        return new StockTransferEntity
        {
            FromStockItemId = from.Id,
            FromStockItem = from,
            ToPharmacyId = toPharmacyId,
            Quantity = quantity,
            Reason = RequiredText(reason, Constraints.ReasonMaxLength, "Razlog transfera je obavezan.",
                "Razlog transfera"),
            Status = StockTransferStatus.Requested,
            RequestedAt = requestedAtUtc,
            RequestedById = requestedById
        };
    }

    /// <summary>
    /// Transition Requested → Approved: the destination manager accepts the packs. Records who and when.
    /// </summary>
    /// <remarks>
    /// The batch is checked again: days have passed since the request, and a batch that has expired meanwhile (or was
    /// recalled) must not be accepted. Needs <see cref="FromStockItem"/> with its Batch loaded.
    /// The quantity is NOT checked again here: the packs are still on the source shelf and may be dispensed until they
    /// are shipped, so the check that matters is the one at Ship (#19), when the packs physically leave.
    /// </remarks>
    /// <exception cref="MarketDomainException">Not Requested, or the batch can no longer be moved.</exception>
    public void Approve(int userId, DateTime approvedAtUtc, DateOnly today)
    {
        if (Status != StockTransferStatus.Requested)
            throw new MarketDomainException("Odobriti se može samo transfer koji čeka odluku (status Zatražen).");

        EnsureBatchCanBeMoved(FromStockItem.Batch, today);

        Status = StockTransferStatus.Approved;
        ApprovedAt = approvedAtUtc;
        ApprovedById = userId;
    }

    /// <summary>
    /// Transition Requested → Rejected: the destination manager refuses, with a required note (issue #18). The note
    /// tells the source why, e.g. "Imamo dovoljno zalihe do kraja roka".
    /// </summary>
    /// <remarks>
    /// The decision is recorded in <see cref="ApprovedAt"/> / <see cref="ApprovedById"/> (see the class remarks): they mean
    /// "who decided and when", and the status Rejected says what the decision was.
    /// </remarks>
    /// <exception cref="MarketDomainException">Not Requested, or the note is empty or too long.</exception>
    public void Reject(int userId, DateTime rejectedAtUtc, string rejectionNote)
    {
        if (Status != StockTransferStatus.Requested)
            throw new MarketDomainException("Odbiti se može samo transfer koji čeka odluku (status Zatražen).");

        RejectionNote = RequiredText(rejectionNote, Constraints.RejectionNoteMaxLength,
            "Napomena o odbijanju je obavezna.", "Napomena o odbijanju");
        Status = StockTransferStatus.Rejected;
        ApprovedAt = rejectedAtUtc;
        ApprovedById = userId;
    }

    /// <summary>
    /// Transition Requested / Approved → Cancelled: the source withdraws the transfer before shipping (issue #18), e.g.
    /// because the packs were sold meanwhile. After Ship the packs are on the road, so it can no longer "not happen".
    /// </summary>
    /// <exception cref="MarketDomainException">Already shipped, received, rejected or cancelled.</exception>
    public void Cancel()
    {
        if (Status is not (StockTransferStatus.Requested or StockTransferStatus.Approved))
            throw new MarketDomainException("Otkazati se može samo transfer koji još nije otpremljen (Zatražen ili Odobren).");

        Status = StockTransferStatus.Cancelled;
    }

    /// <summary>
    /// Packs of a stock item that can still be promised to a new transfer: what is on the shelf minus what other open
    /// transfers already promised. Never below 0 (a dispense after the requests may have taken packs away meanwhile).
    /// Example: 40 on the shelf, one open transfer of 30 → 10 available for the next request.
    /// Used by <see cref="Request"/> and by the stepper's source query, so the form's maximum and the rule are the same.
    /// </summary>
    public static int AvailableQuantity(int stockQuantity, int openTransferQuantity) =>
        Math.Max(0, stockQuantity - openTransferQuantity);

    /// <summary>
    /// The batch rule of issue #18, shared by <see cref="Request"/> and <see cref="Approve"/>. "Expired" is the rule of the
    /// whole project (FefoAllocator.IsUsable, #15): the expiry day is TODAY or earlier, the same day the stock overview
    /// shows the red "Istekla" badge.
    /// </summary>
    private static void EnsureBatchCanBeMoved(BatchEntity batch, DateOnly today)
    {
        if (batch.IsRecalled)
            throw new MarketDomainException($"Serija {batch.LotNumber} je povučena i ne može se premjestiti.");

        if (batch.ExpiryDate <= today)
            throw new MarketDomainException($"Serija {batch.LotNumber} je istekla i ne može se premjestiti; predložite otpis.");
    }

    /// <summary>
    /// A required free text: trimmed, not empty, not longer than <paramref name="maxLength"/>. The validators return the
    /// readable field errors first (400); this is the entity's own last guard.
    /// </summary>
    private static string RequiredText(string? value, int maxLength, string requiredMessage, string fieldName)
    {
        var trimmed = value?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
            throw new MarketDomainException(requiredMessage);

        if (trimmed.Length > maxLength)
            throw new MarketDomainException($"{fieldName} može imati najviše {maxLength} znakova.");

        return trimmed;
    }

    /// <summary>
    /// Single source of truth for the limits: EF configuration (column sizes), validators (400 errors) and the Angular
    /// form (transfer-constraints.ts has the same numbers).
    /// </summary>
    public static class Constraints
    {
        public const int ReasonMaxLength = 500;
        public const int RejectionNoteMaxLength = 500;
    }
}
