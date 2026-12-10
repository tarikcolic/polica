namespace Market.Application.Modules.WriteOffs.Commands.Reject;

/// <summary>
/// Polica (#20): POST api/write-offs/{id}/reject with body { "rejectionNote": "..." }. The manager refuses the proposal:
/// Pending → Rejected. Issue #20: "rejection needs a note". Stock does not change.
/// </summary>
public sealed class RejectWriteOffCommand : IRequest<Unit>
{
    /// <summary>
    /// Taken from the route ({id}), not from the body: [JsonIgnore] hides it from the JSON and Swagger, and the
    /// controller sets it before sending the command (same pattern as RejectStockTransferCommand, #18).
    /// </summary>
    [JsonIgnore]
    public int Id { get; set; }

    /// <summary>Why the manager refuses, max 500 characters. Shown in the list to the proposer.</summary>
    public string? RejectionNote { get; init; }
}
