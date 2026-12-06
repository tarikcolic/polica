using Market.Application.Modules.Employees.Commands.Create;
using Market.Application.Modules.Employees.Commands.SetActive;
using Market.Application.Modules.Employees.Commands.Update;
using Market.Application.Modules.Employees.Queries.GetById;
using Market.Application.Modules.Employees.Queries.List;
using Market.Shared.Constants;
using Market.Shared.Dtos;

namespace Market.API.Controllers;

/// <summary>
/// Polica (#8): the employees of the chain (the starter's users, extended with a pharmacy).
/// </summary>
/// <remarks>
/// No logic here: every action builds a command or query and sends it through MediatR (ISender), which runs the
/// validator and then the handler in the Application layer.
/// Authorization: the "Admin" policy on the CLASS covers every action (claim is_admin = true): 401 without a token,
/// 403 for a manager or pharmacist, before any handler runs. The handlers check IsAdmin again (defense in depth).
/// Everyone reads and edits their OWN profile through api/auth/me, not here.
/// There is no DELETE: an employee is deactivated, so the documents they signed (orders, receipts, write-offs in
/// later issues) keep pointing to an existing user.
/// </remarks>
[ApiController]
[Route("api/employees")]
[Authorize(Policy = PolicyNames.Admin)]
public sealed class EmployeesController(ISender sender) : ControllerBase
{
    /// <summary>
    /// One page of employees, sorted by last and first name; optional filters: search (name or email), role
    /// (1 = Administrator, 2 = Manager, 3 = Pharmacist), pharmacyId, isActive.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PageResult<ListEmployeesQueryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PageResult<ListEmployeesQueryDto>> List([FromQuery] ListEmployeesQuery query, CancellationToken ct)
    {
        return await sender.Send(query, ct);
    }

    /// <summary>
    /// One employee; 404 if it does not exist.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(GetEmployeeByIdQueryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task<GetEmployeeByIdQueryDto> GetById(int id, CancellationToken ct)
    {
        return await sender.Send(new GetEmployeeByIdQuery { Id = id }, ct);
    }

    /// <summary>
    /// Creates an employee account, always active. 201 with { id } and a Location header to GET {id}.
    /// A duplicate email, a missing/inactive pharmacy or a second active manager returns 400 with a field error.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> Create([FromBody] CreateEmployeeCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id }, new { id });
    }

    /// <summary>
    /// Updates an employee's name, email, role and pharmacy. 204 on success. Does not change the password or the
    /// active state.
    /// </summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    public async Task Update(int id, [FromBody] UpdateEmployeeCommand command, CancellationToken ct)
    {
        // The Id comes from the route; the body cannot set it ([JsonIgnore] on the command).
        command.Id = id;
        await sender.Send(command, ct);
        // no return value → 204 No Content (EmptyResultToNoContentFilter)
    }

    /// <summary>
    /// Activates an employee. 204 on success, also when already active. 409 when the employee is a manager and the
    /// pharmacy already has another active manager.
    /// </summary>
    [HttpPost("{id:int}/activate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Activate(int id, CancellationToken ct)
    {
        await sender.Send(new SetEmployeeActiveCommand { Id = id, IsActive = true }, ct);
    }

    /// <summary>
    /// Deactivates an employee: they can no longer log in and are logged out everywhere. 204 on success.
    /// 409 when an administrator tries to deactivate their own account.
    /// </summary>
    [HttpPost("{id:int}/deactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorDto), StatusCodes.Status409Conflict)]
    public async Task Deactivate(int id, CancellationToken ct)
    {
        await sender.Send(new SetEmployeeActiveCommand { Id = id, IsActive = false }, ct);
    }
}
