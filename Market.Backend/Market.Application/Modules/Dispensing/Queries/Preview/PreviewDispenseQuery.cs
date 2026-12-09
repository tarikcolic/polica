using Market.Application.Modules.Dispensing.Common;

namespace Market.Application.Modules.Dispensing.Queries.Preview;

/// <summary>
/// Polica (#15): body of POST api/dispenses/preview: "which lots WOULD be used for these lines?". The same FEFO
/// allocation as the real dispense, but nothing is saved.
/// </summary>
/// <remarks>
/// A QUERY (it changes nothing), sent with POST only because its input is a list of lines, which fits a JSON body much
/// better than a query string (lines[0].medicationId=3&amp;lines[0].quantity=2&amp;…).
/// Only the lines are needed: the type and prescription number do not change which lots are used. The prescription
/// rule is checked by the form and, for real, by the create command.
/// The confirm dialog of the Angular form shows the result, and "Potvrdi" then sends the create command. Between the
/// two, another pharmacist may dispense the same packs; the create command therefore allocates AGAIN on fresh data
/// (and RowVersion catches a change in the last moment).
/// </remarks>
public sealed class PreviewDispenseQuery : IRequest<PreviewDispenseQueryDto>, IDispenseLines
{
    /// <summary>1 to 50 lines, each medication once.</summary>
    public required List<DispenseLineInput> Lines { get; init; }
}
