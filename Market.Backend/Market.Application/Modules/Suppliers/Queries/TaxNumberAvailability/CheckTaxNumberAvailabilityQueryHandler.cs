using Market.Application.Modules.Suppliers.Common;

namespace Market.Application.Modules.Suppliers.Queries.TaxNumberAvailability;

/// <summary>
/// Polica (#9): answers "is this JIB free?" with the SAME query the create/update handlers use
/// (SupplierRuleChecks.IsTaxNumberTakenAsync), so the live check in the form and the check on save cannot disagree.
/// </summary>
public sealed class CheckTaxNumberAvailabilityQueryHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<CheckTaxNumberAvailabilityQuery, CheckTaxNumberAvailabilityQueryDto>
{
    public async Task<CheckTaxNumberAvailabilityQueryDto> Handle(
        CheckTaxNumberAvailabilityQuery request, CancellationToken ct)
    {
        // Only the supplier form uses it, and only the administrator edits suppliers. Without this rule anyone logged
        // in could probe which JIBs are in the database.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može provjeravati JIB dobavljača.");

        var taken = await ctx.IsTaxNumberTakenAsync(request.Value, request.ExcludeId, ct);

        return new CheckTaxNumberAvailabilityQueryDto { Available = !taken };
    }
}
