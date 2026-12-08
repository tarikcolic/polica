using System.Globalization;
using Market.Domain.Common;
using Market.Domain.Entities.Identity;
using Market.Domain.Entities.Pharmacies;
using Market.Domain.Entities.Suppliers;

namespace Market.Domain.Entities.PurchaseOrders;

/// <summary>
/// Polica (#12): a purchase order (narudžba) that a pharmacy's manager sends to a supplier, e.g.
/// "PO-2026-00042, Apoteka Centar → Medica Distribucija, 3 lines". Step 1 of the main flow (#3).
/// </summary>
/// <remarks>
/// Counted entity (C5 in the ER diagram), together with its lines (<see cref="PurchaseOrderItemEntity"/>, C6).
///
/// Design: every change goes through a METHOD of this class, and every property has a private setter.
/// <list type="bullet">
/// <item><see cref="CreateDraft"/> creates it (always in status Draft);</item>
/// <item><see cref="UpdateDraft"/> changes header and lines, only in Draft;</item>
/// <item><see cref="Send"/>, <see cref="Cancel"/> and <see cref="RegisterReceipt"/> are the status transitions
/// (see <see cref="PurchaseOrderStatus"/>).</item>
/// </list>
/// A handler cannot write <c>order.Status = PurchaseOrderStatus.Sent</c>: the compiler rejects it (private set). So the
/// rule of issue #12 "handlers never set Status directly" is enforced by the language, and the transition rules live in
/// one place that a unit test can check without a database (PurchaseOrderStatusUnitTests).
/// EF Core still reads and writes these properties: it can use private setters and the private constructor.
///
/// A purchase order is never deleted (no delete endpoint); it is cancelled instead, so it keeps the audit columns and
/// the soft-delete flag of <see cref="BaseEntity"/> only for consistency with the other entities.
/// </remarks>
public class PurchaseOrderEntity : BaseEntity
{
    /// <summary>
    /// The lines. A private List that only this class changes; outside code sees it as read-only through
    /// <see cref="Items"/>. EF Core finds this field by its name (_items for Items) and fills it when loading with
    /// Include(x => x.Items).
    /// </summary>
    private readonly List<PurchaseOrderItemEntity> _items = new();

    /// <summary>For EF Core only (it materializes rows through it). Code creates orders with <see cref="CreateDraft"/>.</summary>
    private PurchaseOrderEntity() { }

    /// <summary>
    /// Business number, e.g. "PO-2026-00042" (<see cref="FormatNumber"/>). Assigned once, when the draft is created,
    /// from a SQL Server SEQUENCE (see IPurchaseOrderNumberGenerator); unique index in the database.
    /// </summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>Current status. Changed only by the transition methods below.</summary>
    public PurchaseOrderStatus Status { get; private set; }

    /// <summary>
    /// When the order was sent to the supplier, in UTC (a timestamp, datetime2). null while it is a draft (and for a
    /// draft that was cancelled). Set by <see cref="Send"/>.
    /// </summary>
    public DateTime? OrderedAt { get; private set; }

    /// <summary>
    /// The day the delivery is expected (a calendar date without time: DateOnly → SQL date). Must not be in the past
    /// when the order is saved or sent.
    /// </summary>
    public DateOnly ExpectedAt { get; private set; }

    /// <summary>Optional note for the supplier or colleagues, max 500 characters. Empty text is stored as null.</summary>
    public string? Note { get; private set; }

    /// <summary>
    /// FK to the pharmacy that orders. Taken from the manager's own PharmacyId when the draft is created and never
    /// changed. Every handler compares it with the current user's pharmacy (pharmacy scoping, #8).
    /// </summary>
    public int PharmacyId { get; private set; }

    /// <summary>Navigation to the pharmacy, used in projections (x.Pharmacy.Name).</summary>
    public PharmacyEntity Pharmacy { get; private set; } = null!;

    /// <summary>FK to the supplier (#9). Must be active when the draft is saved and when it is sent.</summary>
    public int SupplierId { get; private set; }

    /// <summary>Navigation to the supplier, used in projections (x.Supplier.Name).</summary>
    public SupplierEntity Supplier { get; private set; } = null!;

    /// <summary>FK to the user (the manager) who created the draft.</summary>
    public int CreatedById { get; private set; }

    /// <summary>Navigation to the creator, used in the detail projection (first and last name).</summary>
    public MarketUserEntity CreatedBy { get; private set; } = null!;

    /// <summary>The lines, read-only from outside. Changed only through <see cref="UpdateDraft"/> and <see cref="RegisterReceipt"/>.</summary>
    public IReadOnlyCollection<PurchaseOrderItemEntity> Items => _items;

    /// <summary>
    /// true when at least one pack of any line has arrived. Not a database column (EF maps only properties it can
    /// write; this one only has a getter), computed from the loaded lines.
    /// </summary>
    public bool HasReceivedAnything => _items.Any(x => x.ReceivedQuantity > 0);

    /// <summary>
    /// Creates a new order in status Draft. Called by CreatePurchaseOrderCommandHandler after it has checked the
    /// things that need the database (the supplier and the medications are active).
    /// </summary>
    /// <param name="number">From <see cref="FormatNumber"/> with the next value of the sequence.</param>
    /// <param name="pharmacyId">The manager's own pharmacy (read from the database, not from the request).</param>
    /// <param name="createdById">The manager's user Id.</param>
    /// <param name="supplierId">The chosen supplier.</param>
    /// <param name="expectedAt">Expected delivery day.</param>
    /// <param name="note">Optional note.</param>
    /// <param name="lines">At least one line; no medication twice; every quantity greater than 0.</param>
    /// <exception cref="MarketDomainException">A rule about the lines is broken.</exception>
    public static PurchaseOrderEntity CreateDraft(
        string number,
        int pharmacyId,
        int createdById,
        int supplierId,
        DateOnly expectedAt,
        string? note,
        IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        var order = new PurchaseOrderEntity
        {
            Number = number,
            PharmacyId = pharmacyId,
            CreatedById = createdById,
            Status = PurchaseOrderStatus.Draft
        };

        order.ApplyDraftValues(supplierId, expectedAt, note, lines);
        return order;
    }

    /// <summary>
    /// Replaces the header and the lines of a draft (PUT api/purchase-orders/{id}). Rule of issue #12: editing only
    /// in Draft. A sent order is a document the supplier already has, so it must not change behind their back.
    /// </summary>
    /// <exception cref="MarketDomainException">The order is not a draft, or a rule about the lines is broken.</exception>
    public void UpdateDraft(int supplierId, DateOnly expectedAt, string? note, IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        if (Status != PurchaseOrderStatus.Draft)
            throw new MarketDomainException($"Narudžba {Number} više nije nacrt i ne može se mijenjati.");

        ApplyDraftValues(supplierId, expectedAt, note, lines);
    }

    /// <summary>
    /// Transition Draft → Sent: the manager sends the order to the supplier. Sets <see cref="OrderedAt"/>.
    /// </summary>
    /// <param name="sentAtUtc">The current UTC time (TimeProvider.GetUtcNow() in the handler).</param>
    /// <param name="today">Today in Sarajevo (TimeProvider.GetToday()), for the expected-date rule.</param>
    /// <remarks>
    /// "Now" and "today" come in as parameters instead of being read from the system clock here: the Domain has no
    /// TimeProvider, and a unit test can pass any date it needs.
    /// </remarks>
    /// <exception cref="MarketDomainException">Not a draft, no lines, or the expected date has already passed.</exception>
    public void Send(DateTime sentAtUtc, DateOnly today)
    {
        if (Status != PurchaseOrderStatus.Draft)
            throw new MarketDomainException($"Narudžba {Number} je već poslana ili zatvorena; poslati se može samo nacrt.");

        // CreateDraft and UpdateDraft never leave a draft without lines; this is the last guard.
        if (_items.Count == 0)
            throw new MarketDomainException($"Narudžba {Number} nema nijednu stavku.");

        // Issue #12: ExpectedAt >= today at the moment of sending. A draft saved last week with "expected tomorrow"
        // may be out of date now; the manager has to correct the date first.
        if (ExpectedAt < today)
        {
            throw new MarketDomainException(
                $"Očekivani datum isporuke ({ExpectedAt.ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture)}) je prošao. " +
                "Izmijenite datum prije slanja.");
        }

        Status = PurchaseOrderStatus.Sent;
        OrderedAt = sentAtUtc;
    }

    /// <summary>
    /// Transition to Cancelled. Allowed from Draft, and from Sent only while nothing has been received
    /// (issue #12). Once goods have arrived they are on the shelf, so the order can no longer "not have happened".
    /// </summary>
    /// <exception cref="MarketDomainException">The order is partially/fully received or already cancelled.</exception>
    public void Cancel()
    {
        var canCancel =
            Status == PurchaseOrderStatus.Draft ||
            (Status == PurchaseOrderStatus.Sent && !HasReceivedAnything);

        if (!canCancel)
        {
            throw new MarketDomainException(
                $"Narudžba {Number} se ne može otkazati: otkazati se može samo nacrt ili poslana narudžba prije prvog prijema robe.");
        }

        Status = PurchaseOrderStatus.Cancelled;
    }

    /// <summary>
    /// Transitions Sent/PartiallyReceived → PartiallyReceived/Received: <paramref name="quantity"/> packs of one line
    /// have arrived. Implemented and unit-tested in #12 because it is part of the status machine of issue #12; its
    /// first caller is the goods receipt handler of #13, which calls it once per received batch row.
    /// </summary>
    /// <param name="purchaseOrderItemId">Id of one of this order's lines.</param>
    /// <param name="quantity">Received packs, greater than 0.</param>
    /// <exception cref="MarketDomainException">
    /// Wrong status, unknown line, quantity not positive, or more than was ordered (over-delivery, rejected in #13).
    /// </exception>
    public void RegisterReceipt(int purchaseOrderItemId, int quantity)
    {
        if (Status is not (PurchaseOrderStatus.Sent or PurchaseOrderStatus.PartiallyReceived))
            throw new MarketDomainException($"Na narudžbu {Number} se roba može zaprimiti samo dok je poslana ili djelimično zaprimljena.");

        if (quantity <= 0)
            throw new MarketDomainException("Zaprimljena količina mora biti veća od 0.");

        var item = _items.FirstOrDefault(x => x.Id == purchaseOrderItemId)
            ?? throw new MarketDomainException($"Stavka (ID={purchaseOrderItemId}) ne pripada narudžbi {Number}.");

        if (item.ReceivedQuantity + quantity > item.OrderedQuantity)
        {
            throw new MarketDomainException(
                $"Ne može se zaprimiti više od naručenog: naručeno {item.OrderedQuantity}, " +
                $"već zaprimljeno {item.ReceivedQuantity}, sada {quantity}.");
        }

        item.ReceivedQuantity += quantity;

        // After the change: every line complete → Received (final), otherwise the order stays open.
        Status = _items.All(x => x.ReceivedQuantity == x.OrderedQuantity)
            ? PurchaseOrderStatus.Received
            : PurchaseOrderStatus.PartiallyReceived;
    }

    /// <summary>
    /// The number format of issue #12: "PO-{yyyy}-{00000}", e.g. FormatNumber(2026, 42) = "PO-2026-00042".
    /// </summary>
    /// <remarks>
    /// D5 pads with zeros to 5 digits; from the 100 000th order on the number simply gets a sixth digit.
    /// The sequence does not restart every year, so the counting part keeps growing across years
    /// (PO-2026-00157, then PO-2027-00158). It stays unique, which is what the number is for.
    /// </remarks>
    public static string FormatNumber(int year, int sequenceValue) =>
        $"PO-{year}-{sequenceValue.ToString("D5", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Shared by <see cref="CreateDraft"/> and <see cref="UpdateDraft"/>: checks the lines, sets the header and
    /// synchronizes the lines.
    /// </summary>
    private void ApplyDraftValues(int supplierId, DateOnly expectedAt, string? note, IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        EnsureValidLines(lines);

        SupplierId = supplierId;
        ExpectedAt = expectedAt;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        SyncLines(lines);
    }

    /// <summary>
    /// The line rules of issue #12, as the entity's last guard (the validator already returned readable field errors
    /// for the same rules): at least one line, quantity greater than 0, no medication twice.
    /// </summary>
    private static void EnsureValidLines(IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        if (lines.Count == 0)
            throw new MarketDomainException("Narudžba mora imati bar jednu stavku.");

        if (lines.Any(x => x.Quantity <= 0))
            throw new MarketDomainException("Naručena količina mora biti veća od 0.");

        // Distinct() removes repeated Ids; fewer Ids than lines = some medication is there twice.
        if (lines.Select(x => x.MedicationId).Distinct().Count() != lines.Count)
            throw new MarketDomainException("Isti lijek ne može biti u dvije stavke iste narudžbe.");
    }

    /// <summary>
    /// Makes <see cref="_items"/> match the requested lines, matching them by MEDICATION (a medication appears at most
    /// once per order):
    /// <list type="bullet">
    /// <item>a line whose medication is no longer requested is removed;</item>
    /// <item>a line whose medication is still requested keeps its row and gets the new quantity;</item>
    /// <item>a requested medication without a line gets a new line.</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// Matching by medication (not by line Id, as the starter's order-edit did) means the client does not have to send
    /// line Ids, and the unique index (PurchaseOrderId, MedicationId) can never be hit in the middle of one save
    /// (e.g. by "delete the Paracetamol line and add Paracetamol again").
    /// A removed line is really deleted: EF Core sees that it left the collection of a required relationship
    /// ("orphan") and issues a DELETE on SaveChanges. This happens only in Draft, where no goods receipt can point to
    /// the line yet. See PurchaseOrderItemEntity for why lines are not soft-deleted.
    /// </remarks>
    private void SyncLines(IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        // Medication Id → requested quantity. Unique keys: EnsureValidLines already rejected duplicates.
        var requested = lines.ToDictionary(x => x.MedicationId, x => x.Quantity);

        // 1) Remove the lines that are no longer requested. ToList() makes a copy, because removing from _items while
        //    looping over _items itself would throw.
        foreach (var item in _items.Where(x => !requested.ContainsKey(x.MedicationId)).ToList())
            _items.Remove(item);

        // 2) Update the quantity of the lines that stay.
        foreach (var item in _items)
            item.OrderedQuantity = requested[item.MedicationId];

        // 3) Add a line for every requested medication that has none yet.
        var existing = _items.Select(x => x.MedicationId).ToHashSet();
        foreach (var line in lines.Where(x => !existing.Contains(x.MedicationId)))
            _items.Add(new PurchaseOrderItemEntity(line.MedicationId, line.Quantity));
    }

    /// <summary>
    /// Single source of truth for the limits. Used by the EF configuration (column sizes) and by the FluentValidation
    /// validators (readable 400 errors); the Angular form has the same numbers (purchase-order-constraints.ts).
    /// </summary>
    public static class Constraints
    {
        /// <summary>"PO-2026-00042" is 13 characters; 20 leaves room for a 6-7 digit counter.</summary>
        public const int NumberMaxLength = 20;

        public const int NoteMaxLength = 500;

        /// <summary>Upper limit of lines in one order: protects the API from a huge request; a real order has tens.</summary>
        public const int MaxLines = 100;

        /// <summary>Upper limit of packs in one line: catches a typo such as 1000000 instead of 100.</summary>
        public const int OrderedQuantityMax = 100_000;
    }
}
