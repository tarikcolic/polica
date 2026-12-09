namespace Market.Application.Modules.ExpiryAlerts.Commands.Acknowledge;

/// <summary>Polica (#16): rejects a non-positive Id with 400 before the database is queried.</summary>
public sealed class AcknowledgeExpiryAlertCommandValidator : AbstractValidator<AcknowledgeExpiryAlertCommand>
{
    public AcknowledgeExpiryAlertCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
