using Market.Domain.Common;
using Market.Domain.Entities.CodeLists;

namespace Market.Domain.Entities.Suppliers;

/// <summary>
/// Polica (#9): a supplier (dobavljač), the wholesaler the chain orders medications from, e.g.
/// "Medica Distribucija d.o.o.". The chain administrator maintains them on /admin/suppliers.
/// </summary>
/// <remarks>
/// Counted entity (C3 in the ER diagram). Used from #12 on: every purchase order goes to one supplier, and the
/// manager picks it from the supplier lookup (active suppliers only).
///
/// Deleting a supplier is not offered; it is deactivated instead (<see cref="IsActive"/> = false), because its
/// purchase orders must stay readable. BaseEntity still gives it IsDeleted and the audit columns.
/// </remarks>
public class SupplierEntity : BaseEntity
{
    /// <summary>Company name, e.g. "Medica Distribucija d.o.o.". Required, max 150. Not unique (the JIB is).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// JIB (jedinstveni identifikacioni broj), the company's tax number in Bosnia and Herzegovina: exactly 13 digits.
    /// Unique among the suppliers that are not deleted (checked in the handlers, guarded by a unique index).
    /// Stored as text, not as a number: it is an identifier, not an amount (no arithmetic, and a leading zero must
    /// not be lost). The checksum (control digit) is out of scope for #9; only the format is checked.
    /// </summary>
    public string TaxNumber { get; set; } = string.Empty;

    /// <summary>Contact email for orders, e.g. "narudzbe@medica.ba". Required, max 200, valid format.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Contact phone, e.g. "+387 33 555 100". Required, max 30.</summary>
    public string Phone { get; set; } = string.Empty;

    /// <summary>Street and number, e.g. "Industrijska 5". Required, max 200. The city is a separate FK.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>
    /// FK to <see cref="CityEntity"/>, the same lookup table the pharmacies use (#7). Restrict on delete.
    /// </summary>
    public int CityId { get; set; }

    /// <summary>Navigation property to the city, used by queries (e.g. x.City.Name in the list projection).</summary>
    public CityEntity City { get; set; } = null!;

    /// <summary>
    /// false = deactivated: the supplier keeps its data (and its purchase orders) but is no longer offered in the
    /// purchase order form (#12), because the lookup returns active suppliers only. Changed only through the
    /// activate/deactivate endpoints, so the rule added in #12 ("not while it has an open purchase order") has one
    /// place to live. New suppliers are active.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Single source of truth for the limits. Used by the EF configuration (column sizes) and by the
    /// FluentValidation validators (readable 400 errors before the database is touched).
    /// </summary>
    public static class Constraints
    {
        public const int NameMaxLength = 150;

        /// <summary>A JIB has exactly this many digits (not "at most").</summary>
        public const int TaxNumberLength = 13;

        public const int EmailMaxLength = 200;
        public const int PhoneMaxLength = 30;
        public const int AddressMaxLength = 200;
    }
}
