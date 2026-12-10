namespace Market.Infrastructure.Database.Seeders;

/// <summary>
/// Polica (#22): the fixed DATA of the demo scenario (which medications, which staff, who sells how much), kept apart
/// from the timeline in DemoDataSeeder.cs, so the story can be read without the code that plays it.
/// </summary>
public static partial class DemoDataSeeder
{
    /// <summary>The demo password of every new manager (the same as the existing demo manager, README).</summary>
    private const string ManagerPassword = "Manager123!";

    /// <summary>The demo password of every new pharmacist (the same as the existing demo pharmacist, README).</summary>
    private const string PharmacistPassword = "Employee123!";

    /// <summary>A medication of the demo catalog: the catalog data and the demo purchase cost per pack (KM).</summary>
    private sealed record DemoMedication(
        string Name, string Atc, string Strength, int Pack, bool Rx, int Min, string Manufacturer, int Form, decimal Cost);

    /// <summary>
    /// The 20 medications added to the 10 of DynamicDataSeeder (#10), to about 30. Generic names (INN) with their real
    /// WHO ATC codes; the manufacturer pairing, minimums and costs are demo values. Dosage form Ids are the fixed ones of
    /// StaticDataSeeder (1 Tableta, 2 Kapsula, 3 Sirup, 4 Mast, 5 Injekcija).
    /// </summary>
    private static readonly DemoMedication[] ExtraMedications =
    [
        new("Ibuprofen", "M01AE01", "200 mg", 20, false, 10, "Galenika", 1, 2.10m),
        new("Pantoprazol", "A02BC02", "40 mg", 28, true, 10, "Krka", 1, 6.40m),
        new("Omeprazol", "A02BC01", "20 mg", 14, true, 10, "Krka", 2, 4.20m),
        new("Loratadin", "R06AX13", "10 mg", 10, false, 10, "Bosnalijek", 1, 3.30m),
        new("Cetirizin", "R06AE07", "10 mg", 10, false, 0, "Hemofarm", 1, 3.10m),
        new("Ambroksol", "R05CB06", "30 mg/5 ml", 1, false, 5, "Hemofarm", 3, 4.60m),
        new("Bromheksin", "R05CB02", "8 mg", 20, false, 0, "Bosnalijek", 1, 2.80m),
        new("Amlodipin", "C08CA01", "5 mg", 30, true, 10, "Krka", 1, 4.90m),
        new("Enalapril", "C09AA02", "10 mg", 20, true, 10, "Hemofarm", 1, 3.60m),
        new("Bisoprolol", "C07AB07", "5 mg", 30, true, 5, "Krka", 1, 5.20m),
        new("Lizinopril", "C09AA03", "10 mg", 30, true, 0, "Pliva", 1, 3.90m),
        new("Ciprofloksacin", "J01MA02", "500 mg", 10, true, 5, "Pliva", 1, 7.80m),
        new("Kotrimoksazol", "J01EE01", "480 mg", 20, true, 0, "Galenika", 1, 3.40m),
        new("Flukonazol", "J02AC01", "150 mg", 1, true, 0, "Pliva", 2, 5.60m),
        new("Metoklopramid", "A03FA01", "10 mg", 30, true, 0, "Galenika", 1, 2.90m),
        new("Loperamid", "A07DA03", "2 mg", 20, false, 5, "Bosnalijek", 2, 3.20m),
        new("Hidrokortizon", "D07AA02", "10 mg/g", 1, false, 0, "Belupo", 4, 4.40m),
        new("Pantenol", "D03AX03", "50 mg/g", 1, false, 0, "Belupo", 4, 3.70m),
        new("Askorbinska kiselina", "A11GA01", "500 mg", 30, false, 10, "Bosnalijek", 1, 2.60m),
        new("Magnezij", "A12CC05", "300 mg", 20, false, 0, "Krka", 1, 4.10m)
    ];

    /// <summary>
    /// Demo purchase costs (KM per pack) of the 10 medications DynamicDataSeeder already created (#10), by name and
    /// strength. Receipts use the cost ± a few percent, so the weighted average (#13) differs between batches.
    /// </summary>
    private static readonly Dictionary<(string Name, string Strength), decimal> BaseCosts = new()
    {
        [("Paracetamol", "500 mg")] = 1.80m,
        [("Paracetamol", "120 mg/5 ml")] = 3.10m,
        [("Acetilsalicilna kiselina", "500 mg")] = 2.20m,
        [("Ibuprofen", "400 mg")] = 2.90m,
        [("Diklofenak", "10 mg/g")] = 5.40m,
        [("Amoksicilin", "500 mg")] = 4.50m,
        [("Azitromicin", "500 mg")] = 8.90m,
        [("Ceftriakson", "1 g")] = 6.70m,
        [("Atorvastatin", "20 mg")] = 7.20m,
        [("Metformin", "850 mg")] = 3.80m
    };

    /// <summary>
    /// Average packs per day each pharmacy sells (AP-01, AP-02, AP-03), per medication. The dispenses of the last 60
    /// days are drawn around these rates, so the consumption CLEARLY differs per pharmacy (issue #22) and the transfer
    /// suggestion (#17) has a meaningful order: AP-02 (city centre of Mostar) sells the analgesics and the OTC items
    /// about three times faster than AP-01, AP-03 sells the most antibiotics. 0 = the pharmacy does not stock it (so
    /// it shows up in the low stock list when the medication has a minimum).
    /// The medications that are NOT here are never dispensed: they carry the expiry and write-off scenarios, so their
    /// quantities are exactly what the timeline puts on the shelf.
    /// </summary>
    private static readonly Dictionary<(string Name, string Strength), double[]> DailyRates = new()
    {
        [("Paracetamol", "500 mg")] = [0.6, 2.0, 1.0],
        [("Ibuprofen", "400 mg")] = [0.5, 1.6, 0.9],
        [("Ibuprofen", "200 mg")] = [0.0, 0.7, 0.5],
        [("Acetilsalicilna kiselina", "500 mg")] = [0.3, 0.8, 0.5],
        [("Paracetamol", "120 mg/5 ml")] = [0.3, 0.9, 0.6],
        [("Loratadin", "10 mg")] = [0.4, 1.0, 0.6],
        [("Ambroksol", "30 mg/5 ml")] = [0.3, 0.8, 0.7],
        [("Askorbinska kiselina", "500 mg")] = [0.5, 1.2, 0.8],
        [("Diklofenak", "10 mg/g")] = [0.2, 0.6, 0.0],
        [("Loperamid", "2 mg")] = [0.2, 0.5, 0.3],
        [("Amoksicilin", "500 mg")] = [0.3, 0.6, 1.2],
        [("Azitromicin", "500 mg")] = [0.1, 0.3, 0.6],
        [("Ciprofloksacin", "500 mg")] = [0.0, 0.2, 0.5],
        [("Atorvastatin", "20 mg")] = [0.4, 0.9, 0.6],
        [("Metformin", "850 mg")] = [0.4, 0.8, 0.6],
        [("Pantoprazol", "40 mg")] = [0.3, 0.7, 0.5],
        [("Omeprazol", "20 mg")] = [0.2, 0.5, 0.4],
        [("Amlodipin", "5 mg")] = [0.3, 0.7, 0.5],
        [("Enalapril", "10 mg")] = [0.3, 0.6, 0.4],
        [("Bisoprolol", "5 mg")] = [0.2, 0.5, 0.3]
    };

    /// <summary>A demo employee to create: pharmacy code, role, e-mail and name (fictional people).</summary>
    private sealed record DemoStaff(string PharmacyCode, bool IsManager, string Email, string Firstname, string Lastname, string City);

    /// <summary>
    /// The staff added to the base accounts (issue #22: one manager per pharmacy, two pharmacists per pharmacy). AP-01
    /// already has manager@polica.local and employee@polica.local (DynamicDataSeeder), so it gets one more pharmacist.
    /// </summary>
    private static readonly DemoStaff[] ExtraStaff =
    [
        new("AP-01", false, "pharmacist.ap01@polica.local", "Amila", "Kovačević", "Sarajevo"),
        new("AP-02", true, "manager.ap02@polica.local", "Emir", "Hodžić", "Mostar"),
        new("AP-02", false, "pharmacist1.ap02@polica.local", "Selma", "Begić", "Mostar"),
        new("AP-02", false, "pharmacist2.ap02@polica.local", "Haris", "Mujić", "Mostar"),
        new("AP-03", true, "manager.ap03@polica.local", "Jasmina", "Delić", "Tuzla"),
        new("AP-03", false, "pharmacist1.ap03@polica.local", "Adnan", "Šehić", "Tuzla"),
        new("AP-03", false, "pharmacist2.ap03@polica.local", "Lana", "Babić", "Tuzla")
    ];

    /// <summary>The three demo pharmacies (DynamicDataSeeder, #7), in the order of the rate arrays above.</summary>
    private static readonly string[] PharmacyCodes = ["AP-01", "AP-02", "AP-03"];
}
