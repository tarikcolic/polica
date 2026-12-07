namespace Market.Application.Modules.Medications.Queries.GetById;

/// <summary>
/// Polica (#10): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class GetMedicationByIdQueryValidator : AbstractValidator<GetMedicationByIdQuery>
{
    public GetMedicationByIdQueryValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
