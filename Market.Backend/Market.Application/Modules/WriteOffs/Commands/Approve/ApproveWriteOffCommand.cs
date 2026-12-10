namespace Market.Application.Modules.WriteOffs.Commands.Approve;

/// <summary>
/// Polica (#20): POST api/write-offs/{id}/approve (no body). The manager of the pharmacy confirms the loss:
/// Pending → Approved; the packs leave the shelf.
/// </summary>
public sealed class ApproveWriteOffCommand : IRequest<Unit>
{
    public required int Id { get; init; }
}
