using Market.Application.Abstractions;

namespace Market.Tests;

/// <summary>
/// Polica (#12): stands in for the SQL Server sequence in the integration tests. The InMemory database cannot run
/// <c>SELECT NEXT VALUE FOR ...</c>, so CustomWebApplicationFactory replaces PurchaseOrderNumberGenerator with this
/// counter (the same way it replaces the email sender).
/// </summary>
/// <remarks>
/// Registered as a singleton: one counter for the whole test run, so every order gets a different number, like with
/// the real sequence. Interlocked.Increment makes "add one and read" a single step, safe even if two requests ran at
/// the same time.
/// </remarks>
public sealed class FakePurchaseOrderNumberGenerator : IPurchaseOrderNumberGenerator
{
    private int _current;

    public Task<int> GetNextValueAsync(CancellationToken ct) =>
        Task.FromResult(Interlocked.Increment(ref _current));
}
