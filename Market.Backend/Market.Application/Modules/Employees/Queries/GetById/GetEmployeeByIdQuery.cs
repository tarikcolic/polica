namespace Market.Application.Modules.Employees.Queries.GetById;

/// <summary>
/// Polica (#8): GET api/employees/{id}. Loads one employee, e.g. to fill the edit page.
/// </summary>
public sealed class GetEmployeeByIdQuery : IRequest<GetEmployeeByIdQueryDto>
{
    public required int Id { get; init; }
}
