using Market.Application.Modules.Dispensing.Common;

namespace Market.Application.Modules.Dispensing.Queries.Preview;

/// <summary>
/// Polica (#15): the same line rules as the create command (DispenseLinesValidator), so a preview is never shown for a
/// request that the create command would reject for its format.
/// </summary>
public sealed class PreviewDispenseQueryValidator : AbstractValidator<PreviewDispenseQuery>
{
    public PreviewDispenseQueryValidator()
    {
        Include(new DispenseLinesValidator());
    }
}
