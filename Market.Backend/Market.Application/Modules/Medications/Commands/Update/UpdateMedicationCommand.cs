using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Commands.Update;

/// <summary>
/// Polica (#10): request body of PUT api/medications/{id}. Replaces the medication's data.
/// </summary>
/// <remarks>
/// IsActive is deliberately NOT here: activating and deactivating have their own endpoints, like pharmacies (#7) and
/// suppliers (#9), so a later rule on deactivation has exactly one place to live.
/// </remarks>
public sealed class UpdateMedicationCommand : IRequest<Unit>, IMedicationFields
{
    /// <summary>
    /// Taken from the route ({id}), not from the body: [JsonIgnore] hides it from the JSON and Swagger, and the
    /// controller sets it (command.Id = id) before sending the command.
    /// </summary>
    [JsonIgnore]
    public int Id { get; set; }

    public required string Name { get; set; }
    public required string AtcCode { get; set; }
    public required string Strength { get; set; }
    public required int PackSize { get; set; }
    public required bool IsPrescriptionOnly { get; set; }
    public required int MinStockLevel { get; set; }
    public required int ManufacturerId { get; set; }
    public required int DosageFormId { get; set; }
}
