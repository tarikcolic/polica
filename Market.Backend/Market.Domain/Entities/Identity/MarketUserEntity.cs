// MarketUserEntity.cs
using Market.Domain.Common;
using Market.Domain.Entities.Pharmacies;

namespace Market.Domain.Entities.Identity;

/// <summary>
/// A user of the system. In Polica every user is an employee of the chain (administrator, manager or pharmacist);
/// there are no customers and no self-registration, the administrator creates the accounts on /admin/employees.
/// </summary>
/// <remarks>
/// Polica (#8): per the teaching assistant's note on the topic approval, employees are this STARTER entity extended
/// with <see cref="PharmacyId"/>, not a new Employee table. The starter's columns are kept as they are:
/// <list type="bullet">
/// <item>IsAdmin / IsManager / IsEmployee hold the role (exactly one is true, see <see cref="SetRole"/>);</item>
/// <item>IsEnabled is the "active" flag of the employee screen (no extra IsActive column);</item>
/// <item>Address and City are the free-text profile fields of the starter's "My profile" page.</item>
/// </list>
/// </remarks>
public sealed class MarketUserEntity : BaseEntity
{
    public string Firstname { get; set; } = string.Empty;
    public string Lastname { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// Street and house number, e.g. "Maršala Tita 1". (optional)
    /// </summary>
    public string? Address { get; set; }

    /// <summary>
    /// City, e.g. "Sarajevo". (optional)
    /// </summary>
    public string? City { get; set; }

    public bool IsAdmin { get; set; }
    public bool IsManager { get; set; }
    public bool IsEmployee { get; set; }
    public int TokenVersion { get; set; } = 0;// For global revocation
    public bool IsEnabled { get; set; } = true; // New accounts are enabled unless explicitly disabled
    public ICollection<RefreshTokenEntity> RefreshTokens { get; private set; } = new List<RefreshTokenEntity>();

    /// <summary>
    /// Polica (#8): the pharmacy this employee works in. FK to <see cref="PharmacyEntity"/>, Restrict on delete.
    /// <list type="bullet">
    /// <item>null for the administrator, who works across the whole chain;</item>
    /// <item>required for a manager and a pharmacist (checked by the employee validators and handlers).</item>
    /// </list>
    /// This column is also how a pharmacy knows its manager: Pharmacy has no ManagerId; its manager is the user with
    /// IsManager whose PharmacyId is that pharmacy (see PharmacyEntity). A filtered unique index allows at most one
    /// ACTIVE manager per pharmacy (UserEntityConfiguration).
    /// Handlers never read it from the JWT: IAppCurrentUser.GetPharmacyIdAsync reads it from the database on each
    /// request, so moving an employee to another pharmacy takes effect immediately.
    /// </summary>
    public int? PharmacyId { get; set; }

    /// <summary>Navigation to the pharmacy, used in projections (e.g. x.Pharmacy!.Name in the employee list).</summary>
    public PharmacyEntity? Pharmacy { get; set; }

    /// <summary>
    /// Polica (#8): the role as one value, read from the three starter flags. Not a database column
    /// (UserEntityConfiguration ignores it), so it cannot be used inside an EF query; queries test the flags directly.
    /// The order of the checks matches <see cref="SetRole"/>, which never sets more than one flag.
    /// </summary>
    public UserRole Role =>
        IsAdmin ? UserRole.Administrator
        : IsManager ? UserRole.Manager
        : UserRole.Pharmacist;

    /// <summary>
    /// Polica (#8): sets exactly one of the three starter role flags. The only place in Polica that writes them
    /// (the employee create/update handlers call it), so a user can never be, for example, admin AND manager.
    /// The rule "administrator has no pharmacy, the others have one" needs the database (is the pharmacy active?),
    /// so it stays in the handlers; this method only keeps the flags consistent.
    /// </summary>
    public void SetRole(UserRole role)
    {
        IsAdmin = role == UserRole.Administrator;
        IsManager = role == UserRole.Manager;
        IsEmployee = role == UserRole.Pharmacist;
    }

    /// <summary>
    /// Single source of truth for technical/business constraints.
    /// Used in validators and EF configuration.
    /// </summary>
    public static class Constraints
    {
        public const int FirstnameMaxLength = 100;

        public const int LastnameMaxLength = 100;

        public const int EmailMaxLength = 200;

        public const int AddressMaxLength = 200;

        public const int CityMaxLength = 100;
    }
}
