using Market.Application.Abstractions;

namespace Market.Infrastructure.Database.Seeders;

/// <summary>
/// Polica (#22): fills an EMPTY database with a year of pharmacy work, so every screen of the application has data on a
/// fresh clone: stock with batches at every expiry level, 60 days of dispenses, purchase orders and transfers in every
/// status, and approved write-offs in the last seven months. All dates are relative to TODAY, so the demo never goes
/// stale (issue #22: "fixed dates go stale in a month and the dashboard turns empty").
/// </summary>
/// <remarks>
/// Three layers of data (issue #22: "required data separated from demo data"):
/// <list type="number">
/// <item>Required reference data, in every environment, as part of the migration (HasData): cities, dosage forms,
/// write-off reasons (StaticDataSeeder) and the AppSettings row (AppSettingsEntityConfiguration).</item>
/// <item>The base demo rows of DynamicDataSeeder: the demo accounts, manufacturers, the three pharmacies, two
/// suppliers and ten medications. The integration tests use them too.</item>
/// <item>This seeder: the scenario. Development and Testing only (DatabaseInitializer), never in the integration tests,
/// so their shared InMemory database keeps the small, predictable base set.</item>
/// </list>
///
/// How it works: the scenario is a list of steps, each at a moment in the past ("125 days ago, 10:00: receive order
/// PO-…"). The steps are sorted by time and played one by one: the <see cref="SeedClock"/> is moved to the step's
/// moment, the step calls the SAME domain methods the API handlers call (PurchaseOrderEntity.Send, StockItemEntity.
/// Receive, DispenseEntity.AddItem, StockTransferEntity.Ship, WriteOffEntity.Approve…) and adds the StockMovement of
/// every stock change, and SaveChangesAsync writes it. So the business rules hold for the demo data too, and the sum of
/// the movements of every stock item equals its quantity (acceptance criterion).
///
/// Idempotent: it runs only when the database has no stock items, purchase orders and dispenses yet; otherwise it does
/// nothing, so restarting the API never adds the scenario twice. Deterministic: the "random" parts (how many packs are
/// sold per day, at what time) come from <c>new Random(22)</c>, so every fresh database gets the same data, only
/// shifted to its own today.
/// </remarks>
public static partial class DemoDataSeeder
{
    /// <summary>
    /// Seeds the scenario into an empty database; does nothing otherwise.
    /// </summary>
    /// <param name="options">The options of the application's DatabaseContext (connection string / InMemory name).</param>
    /// <param name="appClock">The application clock: "today" of the scenario and the time zone (Sarajevo).</param>
    /// <param name="orderNumbers">The purchase order number sequence (#12), the same one the API uses.</param>
    /// <param name="dispenseNumbers">The dispense number sequence (#15).</param>
    /// <param name="ct">Cancellation token.</param>
    public static async Task SeedAsync(
        DbContextOptions<DatabaseContext> options,
        TimeProvider appClock,
        IPurchaseOrderNumberGenerator orderNumbers,
        IDispenseNumberGenerator dispenseNumbers,
        CancellationToken ct = default)
    {
        // Its own DatabaseContext with the seed clock: the audit column CreatedAtUtc of every row gets the moment of its
        // step, not "now" (see SeedClock).
        var clock = new SeedClock(appClock.LocalTimeZone);
        await using var db = new DatabaseContext(options, clock);

        // Issue #22: "idempotent: seed only into an empty database".
        if (await db.StockItems.AnyAsync(ct) || await db.PurchaseOrders.AnyAsync(ct) || await db.Dispenses.AnyAsync(ct))
        {
            Console.WriteLine("ℹ️ Demo seed: the database already has stock, orders or dispenses; skipped.");
            return;
        }

        var today = DateOnly.FromDateTime(appClock.GetLocalNow().DateTime);
        var run = new ScenarioRun(db, clock, today, orderNumbers, dispenseNumbers, ct);
        await run.ExecuteAsync();

        Console.WriteLine($"✅ Demo seed: {run.StepCount} steps played (orders, receipts, dispenses, transfers, write-offs).");
    }

    /// <summary>
    /// One playing of the scenario: the state the steps share (the pharmacies and their staff, the stock items and
    /// batches created so far) and the steps themselves.
    /// </summary>
    private sealed class ScenarioRun(
        DatabaseContext db,
        SeedClock clock,
        DateOnly today,
        IPurchaseOrderNumberGenerator orderNumbers,
        IDispenseNumberGenerator dispenseNumbers,
        CancellationToken ct)
    {
        /// <summary>Fixed seed: the same scenario on every fresh database (issue number 22).</summary>
        private readonly Random _random = new(22);

        /// <summary>The steps, sorted by time before they are played; Order keeps the planned order within one moment.</summary>
        private readonly List<(DateOnly Day, int Hour, int Minute, int Order, Func<DateTime, DateOnly, Task> Action)> _steps = [];

        /// <summary>One demo pharmacy: its entity, manager and pharmacists, and its column in the rate arrays.</summary>
        private sealed record Site(int Index, PharmacyEntity Pharmacy, int ManagerId, int[] PharmacistIds);

        private Site[] _sites = [];
        private Dictionary<(string Name, string Strength), MedicationEntity> _medications = [];
        private Dictionary<int, WriteOffReasonEntity> _reasons = [];
        private int[] _supplierIds = [];

        /// <summary>Stock items per (pharmacy, medication), for FEFO and for the steps that pick a batch.</summary>
        private readonly Dictionary<(int PharmacyId, int MedicationId), List<StockItemEntity>> _stock = [];

        /// <summary>Stock items a later step needs by name, e.g. "P1-PARA-20" = AP-01's Paracetamol lot expiring in 20 days.</summary>
        private readonly Dictionary<string, StockItemEntity> _tagged = [];

        private int _lotCounter = 1;

        public int StepCount => _steps.Count;

        public async Task ExecuteAsync()
        {
            await PrepareMasterDataAsync();

            PlanWriteOffHistory();
            PlanMainStock();
            PlanOpenPurchaseOrders();
            PlanDispenses();
            PlanTransfers();
            PlanRecentWriteOffs();

            // Play the steps in time order. Within one minute the planned order decides (e.g. "create" before "send").
            foreach (var step in _steps.OrderBy(x => x.Day).ThenBy(x => x.Hour).ThenBy(x => x.Minute).ThenBy(x => x.Order))
            {
                var utc = clock.SetLocal(step.Day, step.Hour, step.Minute);
                await step.Action(utc, step.Day);
                await db.SaveChangesAsync(ct);
            }
        }

        // ===================================================================================================
        // Master data: staff and the extra medications (created "400 days ago", before everything else)
        // ===================================================================================================

        private async Task PrepareMasterDataAsync()
        {
            clock.SetLocal(today.AddDays(-400), 9, 0);

            var pharmacies = await db.Pharmacies.Where(x => PharmacyCodes.Contains(x.Code)).ToDictionaryAsync(x => x.Code, ct);
            if (pharmacies.Count != PharmacyCodes.Length)
                throw new InvalidOperationException("Demo seed: pharmacies AP-01 to AP-03 are missing (DynamicDataSeeder).");

            // Staff: a manager for AP-02 and AP-03 and the second pharmacists (issue #22: 1 manager, 2 pharmacists per
            // pharmacy). An e-mail that already exists is left alone.
            var hasher = new PasswordHasher<MarketUserEntity>();
            var existingEmails = await db.Users.Select(x => x.Email).ToListAsync(ct);
            foreach (var staff in ExtraStaff.Where(x => !existingEmails.Contains(x.Email)))
            {
                db.Users.Add(new MarketUserEntity
                {
                    Firstname = staff.Firstname,
                    Lastname = staff.Lastname,
                    Email = staff.Email,
                    PasswordHash = hasher.HashPassword(null!, staff.IsManager ? ManagerPassword : PharmacistPassword),
                    City = staff.City,
                    IsManager = staff.IsManager,
                    IsEmployee = !staff.IsManager,
                    IsEnabled = true,
                    PharmacyId = pharmacies[staff.PharmacyCode].Id
                });
            }

            // The 20 extra medications (about 30 with the base ten). Manufacturers by name (demo rows of #6).
            var manufacturers = await db.Manufacturers.ToDictionaryAsync(x => x.Name, x => x.Id, ct);
            var existing = await db.Medications.Select(x => new { x.Name, x.Strength }).ToListAsync(ct);
            foreach (var m in ExtraMedications.Where(m => !existing.Any(e => e.Name == m.Name && e.Strength == m.Strength)))
            {
                db.Medications.Add(new MedicationEntity
                {
                    Name = m.Name,
                    AtcCode = m.Atc,
                    Strength = m.Strength,
                    PackSize = m.Pack,
                    IsPrescriptionOnly = m.Rx,
                    MinStockLevel = m.Min,
                    ManufacturerId = manufacturers[m.Manufacturer],
                    DosageFormId = m.Form,
                    IsActive = true
                });
            }

            await db.SaveChangesAsync(ct);

            // Who works where. Only the @polica.local demo people dispense; the technical "string" and "test" accounts
            // (Swagger, tests) also belong to AP-01 but stay out of the demo history.
            var staffRows = await db.Users
                .Where(x => x.PharmacyId != null && x.IsEnabled && x.Email.EndsWith("@polica.local"))
                .Select(x => new { x.Id, x.PharmacyId, x.IsManager, x.IsEmployee })
                .ToListAsync(ct);

            _sites = PharmacyCodes
                .Select((code, index) =>
                {
                    var pharmacy = pharmacies[code];
                    var manager = staffRows.First(x => x.PharmacyId == pharmacy.Id && x.IsManager).Id;
                    var pharmacists = staffRows.Where(x => x.PharmacyId == pharmacy.Id && x.IsEmployee).Select(x => x.Id).ToArray();
                    return new Site(index, pharmacy, manager, pharmacists);
                })
                .ToArray();

            _medications = await db.Medications.ToDictionaryAsync(x => (x.Name, x.Strength), ct);
            _reasons = await db.WriteOffReasons.ToDictionaryAsync(x => x.Id, ct);
            _supplierIds = await db.Suppliers.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(ct);
        }

        // ===================================================================================================
        // Purchase orders and receipts: the only way stock comes in (issue #22: "seed stock through the same domain
        // operations")
        // ===================================================================================================

        /// <summary>
        /// One line of a demo order: the medication, how many packs are ordered and received, the batch's expiry (as days
        /// from today) and an optional tag, so a later step can find the stock item this batch ends up in.
        /// </summary>
        private sealed record OrderRow(MedicationEntity Medication, int Ordered, int Received, int ExpiryInDays, string? Tag = null);

        /// <summary>Holds an order between its steps (created in one step, sent and received in later ones).</summary>
        private sealed class OrderRef
        {
            public PurchaseOrderEntity Order { get; set; } = null!;
        }

        /// <summary>
        /// Plans the life of one purchase order: created (Draft), optionally sent, optionally received, optionally
        /// cancelled, each at its own day. Several rows of one medication become ONE order line (ordered = their sum),
        /// each row its own batch.
        /// </summary>
        private void PlanOrder(
            Site site, int createdDaysAgo, int? sentDaysAgo, int? receivedDaysAgo, IReadOnlyList<OrderRow> rows,
            int? cancelledDaysAgo = null, int supplierIndex = 0)
        {
            var holder = new OrderRef();
            var manager = site.ManagerId;
            var supplierId = _supplierIds[supplierIndex % _supplierIds.Length];
            // Issue #12: ExpectedAt >= the day it is sent; five days after sending is a normal delivery time.
            var expectedAt = today.AddDays(-(sentDaysAgo ?? createdDaysAgo) + 5);

            Plan(createdDaysAgo, 9, 0, async (_, day) =>
            {
                var lines = rows
                    .GroupBy(x => x.Medication.Id)
                    .Select(g => new PurchaseOrderLine(g.Key, g.Sum(x => x.Ordered)))
                    .ToList();
                var number = PurchaseOrderEntity.FormatNumber(day.Year, await orderNumbers.GetNextValueAsync(ct));
                holder.Order = PurchaseOrderEntity.CreateDraft(number, site.Pharmacy.Id, manager, supplierId, expectedAt,
                    "Demo narudžba", lines);
                db.PurchaseOrders.Add(holder.Order);
            });

            if (sentDaysAgo is { } sent)
                Plan(sent, 9, 30, (utc, day) => { holder.Order.Send(utc, day); return Task.CompletedTask; });

            if (receivedDaysAgo is { } received)
                Plan(received, 8, 15, (utc, day) => { ReceiveRows(site, holder.Order, rows, utc, day); return Task.CompletedTask; });

            if (cancelledDaysAgo is { } cancelled)
                Plan(cancelled, 11, 0, (_, _) => { holder.Order.Cancel(); return Task.CompletedTask; });
        }

        /// <summary>
        /// A goods receipt (#13) of the rows with Received &gt; 0: a new batch per row, its stock item (found or created),
        /// StockItem.Receive (weighted average cost), the receipt row, its StockMovement (Receipt), and the order line's
        /// received quantity (order → PartiallyReceived or Received).
        /// </summary>
        private void ReceiveRows(Site site, PurchaseOrderEntity order, IReadOnlyList<OrderRow> rows, DateTime utc, DateOnly day)
        {
            var pharmacist = site.PharmacistIds[0];
            var deliveryNote = $"OTP-{day:yyyyMMdd}-{site.Pharmacy.Code}";

            foreach (var row in rows.Where(x => x.Received > 0))
            {
                var line = order.Items.Single(x => x.MedicationId == row.Medication.Id);
                var expiry = today.AddDays(row.ExpiryInDays);

                // A new lot per row: made a while before it arrived, never after its expiry.
                var manufactured = day.AddDays(-60) < expiry ? day.AddDays(-60) : expiry.AddDays(-1);
                var lot = $"{row.Medication.AtcCode[..3]}{_lotCounter++:D4}";
                var batch = BatchEntity.Create(row.Medication.Id, lot, manufactured, expiry);
                db.Batches.Add(batch);

                var stock = StockItemEntity.Create(site.Pharmacy.Id, batch);
                db.StockItems.Add(stock);
                StockList(site.Pharmacy.Id, row.Medication.Id).Add(stock);

                // Demo cost: the medication's base cost ± a few percent, so the batches differ.
                var unitCost = Math.Round(CostOf(row.Medication) * (decimal)(0.94 + _random.NextDouble() * 0.14), 2);
                stock.Receive(row.Received, unitCost);

                var receiptItem = GoodsReceiptItemEntity.Create(line, batch, row.Received, unitCost, deliveryNote, pharmacist, utc);
                db.GoodsReceiptItems.Add(receiptItem);
                db.StockMovements.Add(StockMovementEntity.ForReceipt(stock, receiptItem, pharmacist, utc));

                order.RegisterReceipt(line.Id, row.Received);

                if (row.Tag is not null)
                    _tagged[row.Tag] = stock;
            }
        }

        /// <summary>
        /// The write-off history (issue #22: "approved write-offs across the last 6+ months"): every pharmacy received a
        /// few slow medications a year ago; seven lots expired one after another 7 to 1 months ago, and each was written
        /// off (proposed by a pharmacist, approved by the manager) a few days after it expired. That puts a bar in seven
        /// months of the dashboard chart (#21).
        /// </summary>
        private void PlanWriteOffHistory()
        {
            var lots = new (int Site, string Name, string Strength, int ExpiryInDays, int Quantity)[]
            {
                (0, "Kotrimoksazol", "480 mg", -215, 12),
                (1, "Metoklopramid", "10 mg", -185, 10),
                (2, "Lizinopril", "10 mg", -155, 14),
                (0, "Bromheksin", "8 mg", -125, 9),
                (1, "Magnezij", "300 mg", -95, 15),
                (2, "Kotrimoksazol", "480 mg", -65, 8),
                (0, "Metoklopramid", "10 mg", -35, 11)
            };

            for (var s = 0; s < _sites.Length; s++)
            {
                var site = _sites[s];
                var siteLots = lots.Select((lot, index) => (lot, index)).Where(x => x.lot.Site == s).ToList();

                // One order per pharmacy, received 330 days ago (so every lot is at least four months from expiry then).
                var rows = siteLots
                    .Select(x => new OrderRow(Med(x.lot.Name, x.lot.Strength), x.lot.Quantity, x.lot.Quantity,
                        x.lot.ExpiryInDays, $"WO-{x.index}"))
                    .ToList();
                PlanOrder(site, createdDaysAgo: 338, sentDaysAgo: 337, receivedDaysAgo: 330, rows, supplierIndex: s);

                foreach (var (lot, index) in siteLots)
                {
                    var tag = $"WO-{index}";
                    var holder = new WriteOffRef();
                    var proposedDaysAgo = -lot.ExpiryInDays - 2;

                    // Issue #20: proposed by a pharmacist, approved by the manager, the whole expired lot.
                    Plan(proposedDaysAgo, 10, 0, (utc, _) =>
                    {
                        holder.WriteOff = Propose(_tagged[tag], reasonId: 1, lot.Quantity, null, site.PharmacistIds[0], utc);
                        return Task.CompletedTask;
                    });
                    Plan(proposedDaysAgo - 1, 9, 30, (utc, _) =>
                    {
                        Approve(holder.WriteOff, site.ManagerId, utc);
                        return Task.CompletedTask;
                    });
                }
            }
        }

        /// <summary>
        /// The main stock of every pharmacy, from two received orders: one 125 days ago (batches that expire in 4 to 13
        /// months) and one 35 days ago (batches that expire in about a year: the "+365 days" of issue #22). The quantities
        /// follow each pharmacy's sales rate, so 60 days of dispenses leave a sensible rest. The second order also
        /// brings the batches of the expiry scenario: one expiring in 20 days (Second alert level), one in 60 days
        /// (First level); the first order brings the ones that have already expired.
        /// </summary>
        private void PlanMainStock()
        {
            foreach (var site in _sites)
            {
                var older = new List<OrderRow>();
                var newer = new List<OrderRow>();

                foreach (var (key, rates) in DailyRates)
                {
                    var rate = rates[site.Index];
                    if (rate <= 0)
                        continue;

                    var med = _medications[key];
                    var olderQuantity = (int)Math.Ceiling(rate * 60 * 0.9) + 15;
                    var newerQuantity = (int)Math.Ceiling(rate * 60 * 0.5) + 10;
                    older.Add(new OrderRow(med, olderQuantity, olderQuantity, 120 + _random.Next(0, 280)));
                    newer.Add(new OrderRow(med, newerQuantity, newerQuantity, 350 + _random.Next(0, 30)));
                }

                // The expiry scenario per pharmacy (issue #22: "already expired, +20 days, +60 days, +365 days").
                switch (site.Index)
                {
                    case 0:
                        // AP-01 sells Paracetamol slowly; its lot that expires in 20 days is the transfer candidate of #17
                        // (AP-02 sells it three times faster) and is partly transferred there (see PlanTransfers).
                        newer.Add(new OrderRow(Med("Paracetamol", "500 mg"), 45, 45, 20, "P1-PARA-20"));
                        older.Add(new OrderRow(Med("Ceftriakson", "1 g"), 6, 6, -5, "P1-CEF-EXP"));
                        break;
                    case 1:
                        newer.Add(new OrderRow(Med("Cetirizin", "10 mg"), 30, 30, 60, "P2-CET-60"));
                        older.Add(new OrderRow(Med("Pantenol", "50 mg/g"), 8, 8, -2, "P2-PAN-EXP"));
                        break;
                    case 2:
                        newer.Add(new OrderRow(Med("Flukonazol", "150 mg"), 20, 20, 60, "P3-FLU-60"));
                        newer.Add(new OrderRow(Med("Hidrokortizon", "10 mg/g"), 12, 12, 20, "P3-HID-20"));
                        break;
                }

                PlanOrder(site, createdDaysAgo: 133, sentDaysAgo: 132, receivedDaysAgo: 125, older, supplierIndex: site.Index);
                PlanOrder(site, createdDaysAgo: 40, sentDaysAgo: 39, receivedDaysAgo: 35, newer, supplierIndex: site.Index + 1);

                // Shelf locations for the stock of the older order (#14), a day after it arrived.
                Plan(124, 12, 0, (_, _) =>
                {
                    var items = _stock.Where(x => x.Key.PharmacyId == site.Pharmacy.Id).SelectMany(x => x.Value).ToList();
                    for (var i = 0; i < items.Count; i++)
                        items[i].SetShelfLocation($"Regal {(char)('A' + i % 6)}{1 + i / 6}");
                    return Task.CompletedTask;
                });
            }
        }

        /// <summary>
        /// The orders that are not finished (issue #22: "at least one PO in each status"): a partly received one, two
        /// sent ones waiting for the goods, a draft and a cancelled one. With the received orders above, every status
        /// is there.
        /// </summary>
        private void PlanOpenPurchaseOrders()
        {
            var ap01 = _sites[0];
            var ap02 = _sites[1];
            var ap03 = _sites[2];

            // PartiallyReceived: half of the vitamin C arrived, the loperamide not yet.
            PlanOrder(ap01, createdDaysAgo: 11, sentDaysAgo: 10, receivedDaysAgo: 6,
            [
                new OrderRow(Med("Askorbinska kiselina", "500 mg"), 60, 30, 300),
                new OrderRow(Med("Loperamid", "2 mg"), 20, 0, 300)
            ]);

            // Sent: waiting for the goods (the "POs waiting for receipt" of the manager dashboard, #21).
            PlanOrder(ap01, createdDaysAgo: 3, sentDaysAgo: 2, receivedDaysAgo: null,
            [
                new OrderRow(Med("Paracetamol", "500 mg"), 60, 0, 365),
                new OrderRow(Med("Ibuprofen", "400 mg"), 40, 0, 365)
            ], supplierIndex: 1);
            PlanOrder(ap02, createdDaysAgo: 2, sentDaysAgo: 1, receivedDaysAgo: null,
            [
                new OrderRow(Med("Paracetamol", "500 mg"), 100, 0, 365),
                new OrderRow(Med("Askorbinska kiselina", "500 mg"), 50, 0, 365)
            ]);

            // Draft: prepared yesterday, not sent yet.
            PlanOrder(ap01, createdDaysAgo: 1, sentDaysAgo: null, receivedDaysAgo: null,
            [
                new OrderRow(Med("Pantoprazol", "40 mg"), 30, 0, 365),
                new OrderRow(Med("Amlodipin", "5 mg"), 30, 0, 365)
            ]);

            // Cancelled: sent, then withdrawn before anything arrived (#12).
            PlanOrder(ap03, createdDaysAgo: 21, sentDaysAgo: 20, receivedDaysAgo: null,
            [
                new OrderRow(Med("Azitromicin", "500 mg"), 20, 0, 365)
            ], cancelledDaysAgo: 18, supplierIndex: 1);
        }

        // ===================================================================================================
        // Dispenses: every day of the last 60 days, FEFO as of that day
        // ===================================================================================================

        /// <summary>
        /// Issue #22: "dispenses spread over the last 60 days with clearly different consumption per pharmacy". For every
        /// pharmacy, day and medication, the number of packs sold is drawn around the pharmacy's rate (DailyRates); the
        /// sales of a day are grouped into dispenses of one to three lines (prescription medications on prescription
        /// dispenses, the rest over the counter), each at a random time of the working day.
        /// </summary>
        private void PlanDispenses()
        {
            for (var daysAgo = 60; daysAgo >= 1; daysAgo--)
            {
                foreach (var site in _sites)
                {
                    // The day's sales: (medication, packs), one entry per customer.
                    var sales = new List<(MedicationEntity Medication, int Quantity)>();
                    foreach (var (key, rates) in DailyRates)
                    {
                        var rate = rates[site.Index];
                        if (rate <= 0)
                            continue;

                        var packs = (int)Math.Floor(rate * (0.4 + _random.NextDouble() * 1.2) + _random.NextDouble());
                        while (packs > 0)
                        {
                            var take = Math.Min(packs, _random.Next(1, 3));
                            sales.Add((_medications[key], take));
                            packs -= take;
                        }
                    }

                    // Prescription and over-the-counter sales go to different dispenses (#15 rule), 1–3 lines each, never
                    // the same medication twice in one dispense.
                    foreach (var group in sales.GroupBy(x => x.Medication.IsPrescriptionOnly))
                    {
                        var queue = group.OrderBy(_ => _random.Next()).ToList();
                        while (queue.Count > 0)
                        {
                            var lines = new List<(MedicationEntity Medication, int Quantity)>();
                            var size = _random.Next(1, 4);
                            foreach (var sale in queue.ToList())
                            {
                                if (lines.Count == size)
                                    break;
                                if (lines.Any(x => x.Medication.Id == sale.Medication.Id))
                                    continue;
                                lines.Add(sale);
                                queue.Remove(sale);
                            }

                            var pharmacist = site.PharmacistIds[_random.Next(site.PharmacistIds.Length)];
                            var type = group.Key ? DispenseType.Prescription : DispenseType.OverTheCounter;
                            var prescription = group.Key ? $"RP-{_random.Next(10000, 99999)}" : null;
                            Plan(daysAgo, _random.Next(8, 20), _random.Next(0, 60),
                                (utc, day) => DispenseAsync(site, pharmacist, type, prescription, lines, utc, day));
                        }
                    }
                }
            }
        }

        /// <summary>
        /// One dispense (#15): every line is allocated by the FEFO allocator over the pharmacy's batches AS OF THAT DAY
        /// (expired and recalled ones are skipped), and every allocation becomes a DispenseItem (with the cost snapshot,
        /// decrementing its stock item) and a StockMovement (Dispense). A line the shelf cannot cover is cut to what is
        /// there; a dispense left without lines is not created.
        /// </summary>
        private async Task DispenseAsync(
            Site site, int pharmacistId, DispenseType type, string? prescription,
            List<(MedicationEntity Medication, int Quantity)> lines, DateTime utc, DateOnly day)
        {
            var allocations = new List<(StockItemEntity Stock, int Quantity)>();
            foreach (var (medication, quantity) in lines)
            {
                var stockItems = StockList(site.Pharmacy.Id, medication.Id);
                var candidates = stockItems.Select(x =>
                    new FefoCandidate(x.Id, x.Batch.ExpiryDate, x.Batch.LotNumber, x.Batch.IsRecalled, x.Quantity));

                var available = candidates.Where(x => x.Quantity > 0 && FefoAllocator.IsUsable(x.ExpiryDate, x.IsRecalled, day))
                    .Sum(x => x.Quantity);
                var take = Math.Min(quantity, available);
                if (take == 0)
                    continue;

                var result = FefoAllocator.Allocate(candidates, take, day);
                allocations.AddRange(result.Allocations.Select(a => (stockItems.Single(x => x.Id == a.StockItemId), a.Quantity)));
            }

            if (allocations.Count == 0)
                return;

            var number = DispenseEntity.FormatNumber(day.Year, await dispenseNumbers.GetNextValueAsync(ct));
            var dispense = DispenseEntity.Create(number, type, prescription, site.Pharmacy.Id, pharmacistId, utc);
            db.Dispenses.Add(dispense);

            foreach (var (stock, quantity) in allocations)
            {
                var item = dispense.AddItem(stock, quantity);
                db.StockMovements.Add(StockMovementEntity.ForDispense(stock, item, pharmacistId, utc));
            }
        }

        // ===================================================================================================
        // Transfers: one in every status (issue #22), in the last two weeks
        // ===================================================================================================

        /// <summary>Holds a transfer between its steps.</summary>
        private sealed class TransferRef
        {
            public StockTransferEntity Transfer { get; set; } = null!;
        }

        private void PlanTransfers()
        {
            var (ap01, ap02, ap03) = (_sites[0], _sites[1], _sites[2]);

            // Received: AP-01's Paracetamol lot that expires in 20 days goes to AP-02, which sells it faster (#17).
            var received = new TransferRef();
            PlanRequest(received, 12, () => _tagged["P1-PARA-20"], ap02, 10, ap01.ManagerId,
                "Rok ističe za 20 dana, AP-02 ga prodaje tri puta brže");
            Plan(11, 10, 0, (utc, day) => { received.Transfer.Approve(ap02.ManagerId, utc, day); return Task.CompletedTask; });
            Plan(10, 9, 0, (utc, day) => { Ship(received.Transfer, ap01.PharmacistIds[0], utc, day); return Task.CompletedTask; });
            Plan(9, 14, 0, (utc, _) => { Receive(received.Transfer, ap02.PharmacistIds[0], utc); return Task.CompletedTask; });

            // Rejected: AP-03 does not need more loratadine.
            var rejected = new TransferRef();
            PlanRequest(rejected, 8, () => Largest(ap01, "Loratadin", "10 mg"), ap03, 5, ap01.ManagerId, "Višak zalihe");
            Plan(7, 10, 0, (utc, _) =>
            {
                rejected.Transfer.Reject(ap03.ManagerId, utc, "Imamo dovoljno zalihe do kraja roka");
                return Task.CompletedTask;
            });

            // Cancelled: AP-03 withdraws its own request.
            var cancelled = new TransferRef();
            PlanRequest(cancelled, 6, () => _tagged["P3-HID-20"], ap02, 4, ap03.ManagerId, "Rok ističe za 20 dana");
            Plan(5, 9, 0, (_, _) => { cancelled.Transfer.Cancel(); return Task.CompletedTask; });

            // Shipped: on the road to AP-01 (the "incoming shipments" of AP-01's dashboard).
            var shipped = new TransferRef();
            PlanRequest(shipped, 4, () => _tagged["P3-FLU-60"], ap01, 6, ap03.ManagerId, "AP-01 ga češće izdaje");
            Plan(3, 10, 0, (utc, day) => { shipped.Transfer.Approve(ap01.ManagerId, utc, day); return Task.CompletedTask; });
            Plan(2, 9, 0, (utc, day) => { Ship(shipped.Transfer, ap03.PharmacistIds[0], utc, day); return Task.CompletedTask; });

            // Approved: waiting to be shipped by AP-02.
            var approved = new TransferRef();
            PlanRequest(approved, 3, () => _tagged["P2-CET-60"], ap03, 8, ap02.ManagerId, "Sezona alergija, AP-03 traži više");
            Plan(2, 10, 0, (utc, day) => { approved.Transfer.Approve(ap03.ManagerId, utc, day); return Task.CompletedTask; });

            // Requested: waiting for AP-01's manager (the "transfers waiting for my approval" of the demo manager).
            var requested = new TransferRef();
            PlanRequest(requested, 1, () => Largest(ap02, "Paracetamol", "120 mg/5 ml"), ap01, 6, ap02.ManagerId,
                "AP-01 je pri kraju zalihe sirupa");
        }

        /// <summary>
        /// Plans a transfer request (#18) at 11:00 of the given day: the stock item is chosen when the step runs (by tag
        /// or as the pharmacy's largest batch of a medication), and the packs already promised to other open transfers
        /// of that stock item are passed to the entity, as the API handler does.
        /// </summary>
        private void PlanRequest(TransferRef holder, int daysAgo, Func<StockItemEntity> from, Site to, int quantity, int managerId, string reason)
        {
            Plan(daysAgo, 11, 0, (utc, day) =>
            {
                var stock = from();
                var open = db.ChangeTracker.Entries<StockTransferEntity>()
                    .Select(x => x.Entity)
                    .Where(x => x.FromStockItem == stock && x.Status is StockTransferStatus.Requested or StockTransferStatus.Approved)
                    .Sum(x => x.Quantity);
                holder.Transfer = StockTransferEntity.Request(stock, to.Pharmacy.Id, quantity, reason, open, managerId, utc, day);
                db.StockTransfers.Add(holder.Transfer);
                return Task.CompletedTask;
            });
        }

        /// <summary>Ship (#19): the packs leave the source shelf; StockMovement TransferOut.</summary>
        private void Ship(StockTransferEntity transfer, int userId, DateTime utc, DateOnly day)
        {
            transfer.Ship(userId, utc, day);
            db.StockMovements.Add(StockMovementEntity.ForTransferOut(transfer, userId, utc));
        }

        /// <summary>
        /// Receive (#19): the packs go onto the destination's stock item of the SAME batch (found or created); StockMovement
        /// TransferIn.
        /// </summary>
        private void Receive(StockTransferEntity transfer, int userId, DateTime utc)
        {
            var batch = transfer.FromStockItem.Batch;
            var list = StockList(transfer.ToPharmacyId, batch.MedicationId);
            var destination = list.FirstOrDefault(x => x.Batch == batch);
            if (destination is null)
            {
                destination = StockItemEntity.Create(transfer.ToPharmacyId, batch);
                db.StockItems.Add(destination);
                list.Add(destination);
            }

            transfer.Receive(destination, userId, utc);
            db.StockMovements.Add(StockMovementEntity.ForTransferIn(destination, transfer, userId, utc));
        }

        // ===================================================================================================
        // Write-offs of the last two months: approved, rejected and pending (#20)
        // ===================================================================================================

        /// <summary>Holds a write-off between its steps.</summary>
        private sealed class WriteOffRef
        {
            public WriteOffEntity WriteOff { get; set; } = null!;
        }

        private void PlanRecentWriteOffs()
        {
            var (ap01, ap02, ap03) = (_sites[0], _sites[1], _sites[2]);

            // Approved, reason "Ostalo" (needs a note).
            var other = new WriteOffRef();
            Plan(50, 15, 0, (utc, _) =>
            {
                other.WriteOff = Propose(Largest(ap03, "Askorbinska kiselina", "500 mg"), reasonId: 5, 3,
                    "Pakovanja oštećena vlagom u magacinu", ap03.PharmacistIds[0], utc);
                return Task.CompletedTask;
            });
            Plan(49, 9, 0, (utc, _) => { Approve(other.WriteOff, ap03.ManagerId, utc); return Task.CompletedTask; });

            // Approved, reason "Oštećeno pakovanje".
            var damaged = new WriteOffRef();
            Plan(20, 16, 0, (utc, _) =>
            {
                damaged.WriteOff = Propose(Largest(ap02, "Ibuprofen", "400 mg"), reasonId: 2, 2, null, ap02.PharmacistIds[0], utc);
                return Task.CompletedTask;
            });
            Plan(19, 9, 0, (utc, _) => { Approve(damaged.WriteOff, ap02.ManagerId, utc); return Task.CompletedTask; });

            // Rejected, reason "Neodgovarajuće čuvanje" (needs a note); the manager checked and refused.
            var refused = new WriteOffRef();
            Plan(15, 13, 0, (utc, _) =>
            {
                refused.WriteOff = Propose(Largest(ap03, "Loperamid", "2 mg"), reasonId: 4, 2,
                    "Pakovanja stajala uz radijator", ap03.PharmacistIds[1], utc);
                return Task.CompletedTask;
            });
            Plan(14, 9, 0, (utc, _) =>
            {
                refused.WriteOff.Reject(ap03.ManagerId, utc, "Provjereno: temperatura u propisanom rasponu");
                return Task.CompletedTask;
            });

            // Pending: the expired lots waiting for the managers of AP-01 and AP-02 (their dashboard to-do, #21).
            Plan(1, 17, 0, (utc, _) =>
            {
                Propose(_tagged["P1-CEF-EXP"], reasonId: 1, 6, null, ap01.PharmacistIds[0], utc);
                Propose(_tagged["P2-PAN-EXP"], reasonId: 1, 8, null, ap02.PharmacistIds[1], utc);
                return Task.CompletedTask;
            });
        }

        /// <summary>Propose (#20), with the packs of the stock item's other pending proposals, as the API handler does.</summary>
        private WriteOffEntity Propose(StockItemEntity stock, int reasonId, int quantity, string? note, int userId, DateTime utc)
        {
            var pending = db.ChangeTracker.Entries<WriteOffEntity>()
                .Select(x => x.Entity)
                .Where(x => x.StockItem == stock && x.Status == WriteOffStatus.Pending)
                .Sum(x => x.Quantity);
            var writeOff = WriteOffEntity.Propose(stock, _reasons[reasonId], quantity, note, pending, userId, utc);
            db.WriteOffs.Add(writeOff);
            return writeOff;
        }

        /// <summary>Approve (#20): the packs leave the shelf at the cost of this moment; StockMovement WriteOff.</summary>
        private void Approve(WriteOffEntity writeOff, int managerId, DateTime utc)
        {
            writeOff.Approve(managerId, utc);
            db.StockMovements.Add(StockMovementEntity.ForWriteOff(writeOff, managerId, utc));
        }

        // ===================================================================================================
        // Helpers
        // ===================================================================================================

        /// <summary>Adds a step at a Sarajevo wall-clock moment, <paramref name="daysAgo"/> days before today.</summary>
        private void Plan(int daysAgo, int hour, int minute, Func<DateTime, DateOnly, Task> action) =>
            _steps.Add((today.AddDays(-daysAgo), hour, minute, _steps.Count, action));

        private MedicationEntity Med(string name, string strength) => _medications[(name, strength)];

        /// <summary>The demo purchase cost of a medication (KM per pack).</summary>
        private static decimal CostOf(MedicationEntity medication) =>
            ExtraMedications.FirstOrDefault(x => x.Name == medication.Name && x.Strength == medication.Strength)?.Cost
            ?? BaseCosts[(medication.Name, medication.Strength)];

        private List<StockItemEntity> StockList(int pharmacyId, int medicationId)
        {
            if (!_stock.TryGetValue((pharmacyId, medicationId), out var list))
                _stock[(pharmacyId, medicationId)] = list = [];
            return list;
        }

        /// <summary>The pharmacy's stock item of a medication with the most packs right now (for steps that need "some" batch).</summary>
        private StockItemEntity Largest(Site site, string name, string strength) =>
            StockList(site.Pharmacy.Id, Med(name, strength).Id).OrderByDescending(x => x.Quantity).First();
    }
}
