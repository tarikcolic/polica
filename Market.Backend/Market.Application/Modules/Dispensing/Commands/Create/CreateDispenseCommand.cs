using Market.Application.Modules.Dispensing.Common;

namespace Market.Application.Modules.Dispensing.Commands.Create;

/// <summary>
/// Polica (#15): request body of POST api/dispenses. Dispenses medication from the user's own pharmacy; the FEFO
/// allocator picks the batches. Returns the new dispense's Id.
/// </summary>
/// <remarks>
/// Example: <c>{ "type": 1, "prescriptionNumber": "RP-55821", "lines": [ { "medicationId": 3, "quantity": 2 } ] }</c>.
/// There is no PharmacyId, no Number and no batch in the body: the pharmacy is the user's own (read from the database),
/// the number comes from the sequence, and the batches from the allocator. A client cannot dispense from another
/// pharmacy, pick a number, or choose a later-expiring lot.
/// MediatR runs <see cref="CreateDispenseCommandValidator"/> first, then <see cref="CreateDispenseCommandHandler"/>.
/// </remarks>
public sealed class CreateDispenseCommand : IRequest<int>, IDispenseLines
{
    /// <summary>1 = Prescription, 2 = OverTheCounter.</summary>
    public required DispenseType Type { get; init; }

    /// <summary>Required for a prescription (max 50); ignored over the counter.</summary>
    public string? PrescriptionNumber { get; init; }

    /// <summary>1 to 50 lines, each medication once.</summary>
    public required List<DispenseLineInput> Lines { get; init; }
}
