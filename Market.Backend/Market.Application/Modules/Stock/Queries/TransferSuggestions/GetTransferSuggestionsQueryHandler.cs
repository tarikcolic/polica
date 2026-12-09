using Market.Application.Modules.Settings.Common;

namespace Market.Application.Modules.Stock.Queries.TransferSuggestions;

/// <summary>
/// Polica (#17): the transfer destination suggestion for one stock item: the other ACTIVE pharmacies that dispensed its
/// medication in the last N days (TransferSuggestionLookbackDays, Settings #11), highest consumption first, top 5, each
/// with its current usable stock and the packs it can be expected to sell before the batch expires.
/// </summary>
/// <remarks>
/// The suggestion itself is ONE SQL statement (issue #17: "must execute as one SQL GROUP BY", no ToList() before the
/// grouping). It is built from two grouped sub-queries that are only DESCRIBED in C# (IQueryable) and joined; EF Core
/// turns the whole thing into:
/// <code>
/// SELECT TOP(5) p.Id, p.Code + ' ' + p.Name, c.Consumption, COALESCE(s.Quantity, 0) AS CurrentStock
/// FROM (SELECT d.PharmacyId, SUM(i.Quantity) AS Consumption        -- consumption per pharmacy
///       FROM DispenseItems i JOIN Dispenses d … JOIN StockItems … JOIN Batches b …
///       WHERE b.MedicationId = @med AND d.DispensedAt &gt;= @since AND d.PharmacyId &lt;&gt; @source
///       GROUP BY d.PharmacyId) AS c
/// JOIN Pharmacies p ON p.Id = c.PharmacyId                           -- only active pharmacies
/// LEFT JOIN (SELECT s.PharmacyId, SUM(s.Quantity) AS Quantity       -- usable stock per pharmacy
///            FROM StockItems s JOIN Batches b …
///            WHERE b.MedicationId = @med AND b.ExpiryDate &gt; @today AND b.IsRecalled = 0 AND s.PharmacyId &lt;&gt; @source
///            GROUP BY s.PharmacyId) AS s ON s.PharmacyId = p.Id
/// WHERE p.IsActive = 1
/// ORDER BY c.Consumption DESC, p.Code, p.Id
/// </code>
/// The consumption filter (pharmacy, date) is served by the index Dispenses (PharmacyId, DispensedAt) from #15.
/// Before it, two small reads by primary key: the source stock item (and its batch), and the settings row; the current
/// user's pharmacy is read only for a manager. Each pharmacy's estimate is then computed in memory for the (at most 5)
/// returned rows with the pure Domain function TransferSuggestionRules.EstimatedSellThrough (unit tested).
///
/// Why the source and inactive pharmacies are left out: the batch is already in the source, and an inactive pharmacy
/// is never offered as a transfer destination (#7).
/// Why only pharmacies WITH consumption: a pharmacy that did not sell the medication at all cannot "sell it faster",
/// so an empty list honestly means "no demand elsewhere" and the panel offers a write-off instead (#20).
/// </remarks>
public sealed class GetTransferSuggestionsQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IAppSettingsService appSettings,
    TimeProvider timeProvider)
    : IRequestHandler<GetTransferSuggestionsQuery, GetTransferSuggestionsQueryDto>
{
    public async Task<GetTransferSuggestionsQueryDto> Handle(GetTransferSuggestionsQuery request, CancellationToken ct)
    {
        // 1) The source: the stock item with its pharmacy, batch and medication, as one small projection (JOINs, nothing
        //    tracked). Its pharmacy and medication drive everything below.
        var source = await ctx.StockItems
            .AsNoTracking()
            .Where(x => x.Id == request.StockItemId)
            .Select(x => new
            {
                x.Id,
                x.PharmacyId,
                PharmacyName = x.Pharmacy.Code + " " + x.Pharmacy.Name,
                x.Batch.MedicationId,
                MedicationName = x.Batch.Medication.Name,
                MedicationStrength = x.Batch.Medication.Strength,
                x.Batch.LotNumber,
                x.Batch.ExpiryDate,
                x.Quantity
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new MarketNotFoundException($"Stavka zalihe (ID={request.StockItemId}) nije pronađena.");

        // 2) Authorization (issue #17: "manager of the source pharmacy and administrator only"). The endpoint's
        //    "AdminOrManager" policy already turns a pharmacist away; here a manager must also work in the SOURCE
        //    pharmacy (read from the database per request, #8), so a manager of another pharmacy gets 403. The stock item
        //    had to be read first to know its pharmacy; none of its data is returned before this check.
        if (!currentUser.IsAdmin)
        {
            if (!currentUser.IsManager)
                throw new MarketForbiddenException("Prijedlog transfera vidi voditelj apoteke ili administrator.");

            if (await currentUser.GetPharmacyIdAsync(ct) != source.PharmacyId)
                throw new MarketForbiddenException("Serija nije na zalihi vaše apoteke.");
        }

        // 3) The inputs of the query: the look-back period from Settings (#11), the start of that period as a UTC
        //    moment (DispensedAt is UTC), today in Sarajevo for the expiry checks, and the source batch's days left.
        var settings = await appSettings.GetAsync(ct);
        var lookbackDays = settings.TransferSuggestionLookbackDays;
        var since = timeProvider.GetUtcNow().UtcDateTime.AddDays(-lookbackDays);
        var today = timeProvider.GetToday();
        var daysUntilExpiry = ExpiryAlertRules.DaysLeft(source.ExpiryDate, today);

        // Plain local variables, so EF Core sends them as SQL parameters (@medicationId, @sourcePharmacyId).
        var medicationId = source.MedicationId;
        var sourcePharmacyId = source.PharmacyId;

        // 4a) Consumption per pharmacy: packs of THIS medication (any batch) dispensed since the start of the period, in
        //     every pharmacy except the source. Only described here (IQueryable): it becomes a sub-query with GROUP BY.
        //     A dispense row reaches its medication through StockItem → Batch, and its pharmacy and date through Dispense.
        var consumption = ctx.DispenseItems
            .AsNoTracking()
            .Where(i => i.StockItem.Batch.MedicationId == medicationId
                        && i.Dispense.DispensedAt >= since
                        && i.Dispense.PharmacyId != sourcePharmacyId)
            .GroupBy(i => i.Dispense.PharmacyId)
            .Select(g => new { PharmacyId = g.Key, Consumption = g.Sum(i => i.Quantity) });

        // 4b) Current usable stock per pharmacy: packs of this medication that are not expired (days left > 0) and not
        //     recalled, the same "usable" rule as the low stock list (#14). Also only a sub-query with GROUP BY.
        var usableStock = ctx.StockItems
            .AsNoTracking()
            .Where(s => s.Batch.MedicationId == medicationId
                        && s.Batch.ExpiryDate > today
                        && !s.Batch.IsRecalled
                        && s.PharmacyId != sourcePharmacyId)
            .GroupBy(s => s.PharmacyId)
            .Select(g => new { PharmacyId = g.Key, Quantity = g.Sum(s => s.Quantity) });

        // 4c) The suggestion: pharmacies WITH consumption (INNER JOIN: no consumption, no row), only active ones, with
        //     their stock (LEFT JOIN: a pharmacy that sold out has no stock row, and is exactly a good destination; the
        //     missing value is NULL, read as int? and turned into 0 = COALESCE in SQL, as in the low stock list).
        //     Highest consumption first (issue #17); Code and Id only make the order of equal consumptions stable.
        //     Take(5) becomes TOP(5); ToListAsync runs the ONE statement.
        var rows = await (
                from c in consumption
                join p in ctx.Pharmacies.AsNoTracking() on c.PharmacyId equals p.Id
                where p.IsActive
                join s in usableStock on c.PharmacyId equals s.PharmacyId into stockMatches
                from s in stockMatches.DefaultIfEmpty()
                orderby c.Consumption descending, p.Code, p.Id
                select new
                {
                    PharmacyId = p.Id,
                    PharmacyName = p.Code + " " + p.Name,
                    c.Consumption,
                    CurrentStock = (int?)s.Quantity ?? 0
                })
            .Take(TransferSuggestionRules.MaxSuggestions)
            .ToListAsync(ct);

        // 5) The estimate per row, in memory (at most 5 rows): consumption / lookbackDays * daysUntilExpiry, rounded down.
        return new GetTransferSuggestionsQueryDto
        {
            StockItemId = source.Id,
            PharmacyId = source.PharmacyId,
            PharmacyName = source.PharmacyName,
            MedicationId = source.MedicationId,
            MedicationName = source.MedicationName,
            MedicationStrength = source.MedicationStrength,
            LotNumber = source.LotNumber,
            ExpiryDate = source.ExpiryDate,
            DaysUntilExpiry = daysUntilExpiry,
            Quantity = source.Quantity,
            LookbackDays = lookbackDays,
            Suggestions = rows
                .Select(r => new GetTransferSuggestionsQueryItemDto
                {
                    PharmacyId = r.PharmacyId,
                    PharmacyName = r.PharmacyName,
                    Consumption = r.Consumption,
                    CurrentStock = r.CurrentStock,
                    EstimatedSellThrough = TransferSuggestionRules.EstimatedSellThrough(
                        r.Consumption, lookbackDays, daysUntilExpiry)
                })
                .ToList()
        };
    }
}
