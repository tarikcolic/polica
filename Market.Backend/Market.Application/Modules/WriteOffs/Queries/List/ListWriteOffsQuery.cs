namespace Market.Application.Modules.WriteOffs.Queries.List;

/// <summary>
/// Polica (#20): GET api/write-offs: one page of write-offs, newest proposal first. Issue #20: "paged list of pending
/// write-offs for managers"; the status filter shows the decided ones too.
/// </summary>
/// <remarks>
/// Example: <c>GET api/write-offs?status=1&amp;paging.page=1&amp;paging.pageSize=10</c> (1 = Pending).
/// </remarks>
public sealed class ListWriteOffsQuery : BasePagedQuery<ListWriteOffsQueryDto>
{
    /// <summary>Only this status; null = all.</summary>
    public WriteOffStatus? Status { get; init; }

    /// <summary>Administrator only: one pharmacy; null = the whole chain. Ignored for a manager or pharmacist.</summary>
    public int? PharmacyId { get; init; }
}
