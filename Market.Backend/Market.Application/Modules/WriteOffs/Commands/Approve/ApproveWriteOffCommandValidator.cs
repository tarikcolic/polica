namespace Market.Application.Modules.WriteOffs.Commands.Approve;

/// <summary>
/// Polica (#20): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class ApproveWriteOffCommandValidator : AbstractValidator<ApproveWriteOffCommand>
{
    public ApproveWriteOffCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
