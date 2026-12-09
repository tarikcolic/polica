using Market.Application.Abstractions;

namespace Market.Infrastructure.Database;

/// <summary>
/// Polica (#15): SQL Server implementation of <see cref="IDispenseNumberGenerator"/>. Reads the next value of the
/// SEQUENCE <see cref="SequenceName"/>, which DatabaseConfiguration.OnModelCreating declares (HasSequence) and the
/// migration AddDispenses creates (CREATE SEQUENCE). The same technique as PurchaseOrderNumberGenerator (#12).
/// </summary>
/// <remarks>
/// Registered as scoped (Infrastructure DependencyInjection), because it uses the scoped DatabaseContext.
/// A sequence value is never returned twice and is not given back when the transaction rolls back (e.g. a dispense that
/// hit a concurrency conflict), so the numbers can have gaps. Document numbers only have to be unique.
/// </remarks>
public sealed class DispenseNumberGenerator(DatabaseContext db) : IDispenseNumberGenerator
{
    /// <summary>Name of the sequence in the database (schema dbo).</summary>
    public const string SequenceName = "DispenseNumbers";

    /// <summary>
    /// The whole query as a compile-time constant: no user input is ever part of it, so there is no SQL injection risk.
    /// EF Core expects the single column of a scalar SqlQuery to be called "Value".
    /// </summary>
    private const string NextValueSql = "SELECT NEXT VALUE FOR [dbo].[" + SequenceName + "] AS [Value]";

    public async Task<int> GetNextValueAsync(CancellationToken ct)
    {
        // ToListAsync (not SingleAsync): SingleAsync would wrap the SQL in a subquery, and SQL Server does not allow
        // NEXT VALUE FOR inside a subquery (see PurchaseOrderNumberGenerator).
        var values = await db.Database
            .SqlQueryRaw<int>(NextValueSql)
            .ToListAsync(ct);

        return values.Single();
    }
}
