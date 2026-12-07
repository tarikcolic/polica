namespace Market.Application.Modules.Medications.Queries.List;

/// <summary>
/// Polica (#10): the columns the catalog can be sorted by (?sortBy=Name or ?sortBy=AtcCode; ASP.NET Core reads an enum
/// from the query string by name, ignoring letter case, or by number).
/// </summary>
/// <remarks>
/// An enum instead of a free-text column name: the client can only choose from these values, so a request can never
/// sort by a column that has no index or that does not exist (anything else is a 400 from model binding).
/// </remarks>
public enum MedicationSortBy
{
    /// <summary>Alphabetically by name (then strength and pack size). The default.</summary>
    Name = 1,

    /// <summary>By ATC code, so medications of the same therapeutic group (e.g. all N02…) are next to each other.</summary>
    AtcCode = 2
}
