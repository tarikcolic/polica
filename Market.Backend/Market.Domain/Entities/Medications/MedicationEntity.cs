using Market.Domain.Common;
using Market.Domain.Entities.CodeLists;

namespace Market.Domain.Entities.Medications;

/// <summary>
/// Polica (#10): a medication of the chain's catalog, e.g. "Paracetamol 500 mg, tableta, 20 kom, Bosnalijek".
/// One catalog for the whole chain; the administrator maintains it, every role reads and searches it.
/// </summary>
/// <remarks>
/// Counted entity (C4 in the ER diagram). It describes WHAT is sold, not how much of it a pharmacy has: the concrete
/// boxes on the shelf are batches (#13, Batch → MedicationId) with stock per pharmacy (StockItem). Purchase order
/// lines (#12) and dispensing (#15) pick a medication through the autocomplete search (active ones only).
///
/// Deleting a medication is not offered; it is deactivated instead (<see cref="IsActive"/> = false). From #13 on,
/// batches point to it, so its history (receipts, dispenses, write-offs) must stay readable.
/// </remarks>
public class MedicationEntity : BaseEntity
{
    /// <summary>Generic or trade name, e.g. "Paracetamol". Required, max 150.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// ATC code (Anatomical Therapeutic Chemical classification, WHO), level 5 = the active substance, e.g. "N02BE01"
    /// (N = nervous system, 02 = analgesics, B = other analgesics, E = anilides, 01 = paracetamol).
    /// Always 7 characters: a letter, 2 digits, 2 letters, 2 digits. Stored in UPPERCASE (the handlers convert it),
    /// so a search by prefix ("N02") finds it without caring about letter case.
    /// Not unique: the same substance comes in many strengths, packs and from many manufacturers.
    /// </summary>
    public string AtcCode { get; set; } = string.Empty;

    /// <summary>Amount of the active substance as text, e.g. "500 mg" or "250 mg/5 ml". Required, max 50.</summary>
    public string Strength { get; set; } = string.Empty;

    /// <summary>
    /// Units in one pack (box), e.g. 20 tablets. Greater than 0. Stock everywhere in Polica is counted in PACKS;
    /// this number is information for the pharmacist, not a unit of stock (partial packs are out of scope).
    /// </summary>
    public int PackSize { get; set; }

    /// <summary>true = issued only on prescription (Rp.); shown as a badge in the catalog.</summary>
    public bool IsPrescriptionOnly { get; set; }

    /// <summary>
    /// Minimum stock in PACKS that each pharmacy should keep. 0 = no minimum. One value for the whole chain, applied to
    /// every pharmacy by the "low stock" list of the stock overview (#14).
    /// </summary>
    public int MinStockLevel { get; set; }

    /// <summary>FK to the manufacturer (code list from #6). Restrict on delete.</summary>
    public int ManufacturerId { get; set; }

    /// <summary>Navigation to the manufacturer, used in projections (x.Manufacturer.Name).</summary>
    public ManufacturerEntity Manufacturer { get; set; } = null!;

    /// <summary>FK to the dosage form (code list from #6), e.g. "Tableta". Restrict on delete.</summary>
    public int DosageFormId { get; set; }

    /// <summary>Navigation to the dosage form, used in projections (x.DosageForm.Name).</summary>
    public DosageFormEntity DosageForm { get; set; } = null!;

    /// <summary>
    /// false = deactivated: still in the catalog (and in old documents), but no longer offered in the autocomplete of
    /// purchase order lines (#12) and dispensing (#15). Changed only through the activate/deactivate endpoints.
    /// New medications are active.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Single source of truth for the limits. Used by the EF configuration (column sizes) and by the
    /// FluentValidation validators (readable 400 errors before the database is touched).
    /// </summary>
    public static class Constraints
    {
        public const int NameMaxLength = 150;

        /// <summary>An ATC code (level 5) has exactly this many characters.</summary>
        public const int AtcCodeLength = 7;

        public const int StrengthMaxLength = 50;

        /// <summary>
        /// Letter, 2 digits, 2 letters, 2 digits, e.g. N02BE01 (the pattern from issue #10). [0-9] instead of \d,
        /// because in .NET \d also accepts digits of other scripts (e.g. Arabic-Indic digits).
        /// Applied to the UPPERCASED value, so "n02be01" is accepted and stored as "N02BE01".
        /// </summary>
        public const string AtcCodePattern = "^[A-Z][0-9]{2}[A-Z]{2}[0-9]{2}$";
    }
}
