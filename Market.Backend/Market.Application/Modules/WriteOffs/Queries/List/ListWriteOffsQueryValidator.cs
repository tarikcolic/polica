namespace Market.Application.Modules.WriteOffs.Queries.List;

/// <summary>
/// Polica (#20): an unknown status number is a 400, not an empty list.
/// </summary>
public sealed class ListWriteOffsQueryValidator : AbstractValidator<ListWriteOffsQuery>
{
    public ListWriteOffsQueryValidator()
    {
        RuleFor(x => x.Status)
            .IsInEnum()
            .When(x => x.Status is not null)
            .WithMessage("Nepoznat status otpisa.");
    }
}
