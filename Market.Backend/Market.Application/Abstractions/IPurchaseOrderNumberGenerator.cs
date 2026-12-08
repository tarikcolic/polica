namespace Market.Application.Abstractions;

/// <summary>
/// Polica (#12): hands out the counting part of a purchase order number (the 42 in "PO-2026-00042").
/// </summary>
/// <remarks>
/// Issue #12: the number comes from a SQL Server SEQUENCE. The Application layer only asks for "the next value";
/// HOW it is produced is an Infrastructure detail (dependency inversion, like IEmailSender):
/// <list type="bullet">
/// <item>the API uses PurchaseOrderNumberGenerator (Infrastructure), which runs <c>SELECT NEXT VALUE FOR ...</c>;</item>
/// <item>the integration tests run on the InMemory database, which has no sequences, so CustomWebApplicationFactory
/// replaces it with a simple counter.</item>
/// </list>
/// Why a sequence and not "SELECT MAX(...) + 1": two managers saving at the same moment would both read the same
/// maximum and get the same number. A sequence gives every caller a different value, even in parallel.
/// The year and the "PO-" format are added by PurchaseOrderEntity.FormatNumber (Domain).
/// </remarks>
public interface IPurchaseOrderNumberGenerator
{
    /// <summary>The next value of the sequence: 1, 2, 3, ... (never the same value twice).</summary>
    Task<int> GetNextValueAsync(CancellationToken ct);
}
