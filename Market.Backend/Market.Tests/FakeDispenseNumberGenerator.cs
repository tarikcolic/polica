using Market.Application.Abstractions;

namespace Market.Tests;

/// <summary>
/// Polica (#15): stands in for the DispenseNumbers SQL Server sequence in the integration tests, exactly like
/// FakePurchaseOrderNumberGenerator (#12): the InMemory database cannot run <c>SELECT NEXT VALUE FOR ...</c>, so
/// CustomWebApplicationFactory replaces DispenseNumberGenerator with this counter.
/// </summary>
/// <remarks>
/// A singleton: one counter for the whole test run, so every dispense gets a different number. Interlocked.Increment
/// makes "add one and read" a single step, safe even if two requests ran at the same time.
/// </remarks>
public sealed class FakeDispenseNumberGenerator : IDispenseNumberGenerator
{
    private int _current;

    public Task<int> GetNextValueAsync(CancellationToken ct) =>
        Task.FromResult(Interlocked.Increment(ref _current));
}
