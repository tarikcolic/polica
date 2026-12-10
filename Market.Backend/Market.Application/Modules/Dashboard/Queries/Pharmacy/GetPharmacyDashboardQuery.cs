namespace Market.Application.Modules.Dashboard.Queries.Pharmacy;

/// <summary>
/// Polica (#21): GET api/dashboard/pharmacy. The pharmacy manager's dashboard of their OWN pharmacy: the same cards as
/// the chain dashboard (scoped), the to-do panel and the medications below their minimum. No parameters: the pharmacy
/// is the manager's own, read from the database, so no URL can show another pharmacy (acceptance criterion).
/// </summary>
public sealed class GetPharmacyDashboardQuery : IRequest<GetPharmacyDashboardQueryDto>
{
}
