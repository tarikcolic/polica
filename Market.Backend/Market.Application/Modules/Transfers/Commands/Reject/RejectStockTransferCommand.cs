namespace Market.Application.Modules.Transfers.Commands.Reject;

/// <summary>
/// Polica (#18): POST api/transfers/{id}/reject with body { "rejectionNote": "..." }. The destination pharmacy's manager
/// refuses the packs: Requested → Rejected. Issue #18: the note is required.
/// </summary>
public sealed class RejectStockTransferCommand : IRequest<Unit>
{
    /// <summary>
    /// Taken from the route ({id}), not from the body: [JsonIgnore] hides it from the JSON and Swagger, and the
    /// controller sets it (command.Id = id) before sending the command (same pattern as UpdatePurchaseOrderCommand).
    /// </summary>
    [JsonIgnore]
    public int Id { get; set; }

    /// <summary>Why the destination refuses, max 500 characters. Shown to the source on its outgoing tab.</summary>
    public string? RejectionNote { get; init; }
}
