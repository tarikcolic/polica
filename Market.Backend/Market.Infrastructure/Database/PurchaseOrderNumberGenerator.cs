using Market.Application.Abstractions;

namespace Market.Infrastructure.Database;

/// <summary>
/// Polica (#12): SQL Server implementation of <see cref="IPurchaseOrderNumberGenerator"/>. Reads the next value of the
/// SEQUENCE <see cref="SequenceName"/>, which DatabaseConfiguration.OnModelCreating declares (HasSequence) and the
/// migration AddPurchaseOrders creates (CREATE SEQUENCE).
/// </summary>
/// <remarks>
/// Registered as scoped (Infrastructure DependencyInjection), because it uses the scoped DatabaseContext.
/// A sequence value is never returned twice and is not given back when the transaction rolls back or the draft is
/// cancelled, so the numbers can have gaps. That is normal for document numbers; they only have to be unique.
/// </remarks>
public sealed class PurchaseOrderNumberGenerator(DatabaseContext db) : IPurchaseOrderNumberGenerator
{
    /// <summary>Name of the sequence in the database (schema dbo).</summary>
    public const string SequenceName = "PurchaseOrderNumbers";

    /// <summary>
    /// The whole query as a compile-time constant (const + const = const): no user input is ever part of it, so there
    /// is no SQL injection risk. EF Core expects the single column of a scalar SqlQuery to be called "Value".
    /// </summary>
    private const string NextValueSql = "SELECT NEXT VALUE FOR [dbo].[" + SequenceName + "] AS [Value]";

    public async Task<int> GetNextValueAsync(CancellationToken ct)
    {
        // SqlQueryRaw<int>: a raw SQL query that returns one int column.
        // ToListAsync (not SingleAsync): SingleAsync would wrap the SQL in a subquery (SELECT TOP(2) ... FROM (...)),
        // and SQL Server does not allow NEXT VALUE FOR inside a subquery. Without LINQ operators EF sends the SQL as is.
        var values = await db.Database
            .SqlQueryRaw<int>(NextValueSql)
            .ToListAsync(ct);

        return values.Single();
    }
}
