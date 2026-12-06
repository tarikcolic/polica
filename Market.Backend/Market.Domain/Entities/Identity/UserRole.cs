namespace Market.Domain.Entities.Identity;

/// <summary>
/// Polica (#8): the ONE role of an employee, as the employee screen and the API see it.
/// </summary>
/// <remarks>
/// The database keeps the starter's three bool columns (IsAdmin, IsManager, IsEmployee): the JWT claims, the "Admin"
/// policy and the Angular guards already read them. This enum is only the "pick exactly one" view on top of them:
/// <see cref="MarketUserEntity.SetRole"/> turns a role into the three flags and <see cref="MarketUserEntity.Role"/>
/// turns them back. That way a user can never end up with two roles at once.
///
/// Sent over JSON as a number (1, 2, 3): the API has no JsonStringEnumConverter. The explicit values keep the
/// numbers stable if a role is ever added or the order changes; the Angular enum (employees-api.model.ts) uses
/// the same numbers.
/// </remarks>
public enum UserRole
{
    /// <summary>Chain administrator (IsAdmin). Works across the whole chain, so has NO pharmacy.</summary>
    Administrator = 1,

    /// <summary>Pharmacy manager (IsManager). Belongs to exactly one pharmacy; at most one active per pharmacy.</summary>
    Manager = 2,

    /// <summary>
    /// Pharmacist (farmaceut). Stored in the starter's IsEmployee column (the starter called this role "employee").
    /// Belongs to exactly one pharmacy.
    /// </summary>
    Pharmacist = 3
}
