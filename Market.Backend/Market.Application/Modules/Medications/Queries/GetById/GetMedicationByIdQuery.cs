namespace Market.Application.Modules.Medications.Queries.GetById;

/// <summary>
/// Polica (#10): GET api/medications/{id}. Loads one medication, e.g. to fill the edit page.
/// </summary>
public sealed class GetMedicationByIdQuery : IRequest<GetMedicationByIdQueryDto>
{
    public required int Id { get; init; }
}
