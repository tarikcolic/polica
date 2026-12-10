namespace Market.Application.Modules.Dashboard.Queries.Chain;

/// <summary>
/// Polica (#21): GET api/dashboard/chain. The chain administrator's dashboard: the figure cards of the whole chain, the
/// write-off loss per month of the last 12 months, and a table per pharmacy. No parameters.
/// </summary>
public sealed class GetChainDashboardQuery : IRequest<GetChainDashboardQueryDto>
{
}
