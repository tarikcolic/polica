namespace Market.Application.Abstractions;

/// <summary>
/// Polica (#15): hands out the counting part of a dispense number (the 17 in "DSP-2026-00017").
/// </summary>
/// <remarks>
/// The same design as <see cref="IPurchaseOrderNumberGenerator"/> (#12), with its own SQL Server SEQUENCE
/// (DispenseNumbers), so dispenses and purchase orders are counted separately:
/// <list type="bullet">
/// <item>the API uses DispenseNumberGenerator (Infrastructure), which runs <c>SELECT NEXT VALUE FOR ...</c>;</item>
/// <item>the integration tests (InMemory database, no sequences) replace it with a counter in
/// CustomWebApplicationFactory.</item>
/// </list>
/// A separate interface instead of a parameter on the #12 one: each document type has exactly one sequence, a handler
/// asks only for the one it needs, and the merged #12 code stays unchanged.
/// Why a sequence and not "SELECT MAX(...) + 1": two pharmacists saving at the same moment would read the same maximum
/// and get the same number; a sequence gives every caller a different value, even in parallel.
/// </remarks>
public interface IDispenseNumberGenerator
{
    /// <summary>The next value of the sequence: 1, 2, 3, ... (never the same value twice).</summary>
    Task<int> GetNextValueAsync(CancellationToken ct);
}
