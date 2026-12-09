namespace Market.Application.Modules.Dispensing.Common;

/// <summary>
/// Polica (#15): the lines that CreateDispenseCommand and PreviewDispenseQuery have in common.
/// </summary>
/// <remarks>
/// Same idea as IPurchaseOrderFields (#12): <see cref="DispenseLinesValidator"/> validates this interface once, and both
/// validators pull it in with Include(...); <see cref="DispenseAllocation.PlanAsync"/> allocates the lines for both
/// handlers. So the preview and the real dispense can never disagree about the line rules or the allocation.
/// </remarks>
public interface IDispenseLines
{
    /// <summary>1 to 50 lines, each with a different medication.</summary>
    List<DispenseLineInput> Lines { get; }
}
