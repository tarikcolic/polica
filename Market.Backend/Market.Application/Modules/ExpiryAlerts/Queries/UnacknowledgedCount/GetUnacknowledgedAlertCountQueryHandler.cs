using Market.Application.Modules.ExpiryAlerts.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.ExpiryAlerts.Queries.UnacknowledgedCount;

/// <summary>
/// Polica (#16): counts the alerts that need attention (ExpiryAlertFilters.NeedingAttention: unacknowledged AND open)
/// in the user's pharmacy. One <c>SELECT COUNT(*)</c>; the Angular layout calls it on every navigation, so it must be
/// cheap.
/// </summary>
/// <remarks>
/// Acceptance criterion "badge count matches unacknowledged alerts": the alert list with acknowledged=false and resolved
/// hidden runs exactly the same filters (InPharmacy + Unacknowledged + Open), so the two numbers cannot drift apart.
/// </remarks>
public sealed class GetUnacknowledgedAlertCountQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<GetUnacknowledgedAlertCountQuery, UnacknowledgedAlertCountDto>
{
    public async Task<UnacknowledgedAlertCountDto> Handle(GetUnacknowledgedAlertCountQuery request, CancellationToken ct)
    {
        // No pharmacy filter in the request: staff → their own pharmacy, administrator → the whole chain (null).
        var pharmacyId = await currentUser.GetVisiblePharmacyIdAsync(requestedPharmacyId: null, ct);

        var count = await ctx.ExpiryAlerts
            .AsNoTracking()
            .InPharmacy(pharmacyId)
            .NeedingAttention()
            .CountAsync(ct);

        return new UnacknowledgedAlertCountDto { Count = count };
    }
}
