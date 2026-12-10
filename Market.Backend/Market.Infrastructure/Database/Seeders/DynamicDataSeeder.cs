using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Market.Domain.Entities.Identity;

namespace Market.Infrastructure.Database.Seeders;

/// <summary>
/// Dynamic seeder koji se pokreće u runtime-u,
/// obično pri startu aplikacije (npr. u Program.cs).
/// Koristi se za unos demo/test podataka koji nisu dio migracije.
/// </summary>
/// <remarks>
/// Polica (#4): the starter's shop demo data (product categories, products, customer orders, promotions,
/// exchange rates and the three demo customers) was removed with those modules. Only the staff accounts
/// remain: one per role (admin, manager, employee) plus the "string" (Swagger) and "test" (tests) users.
/// The staff accounts use the @polica.local domain (the starter used @market.local); ".local" is a reserved
/// domain that never receives real email. Tests log in with the same addresses (CustomWebApplicationFactory).
/// The full scenario (stock, orders, dispenses, transfers, write-offs with dates relative to today) is added by
/// DemoDataSeeder (#22) in Development and Testing; this seeder stays the small base set the integration tests use.
/// Polica (#6): demo manufacturers (code list) are seeded here too.
/// Polica (#7): three demo pharmacies (AP-01 to AP-03).
/// Polica (#8): the demo manager and pharmacists are assigned to AP-01.
/// Polica (#9): two demo suppliers.
/// Polica (#10): ten demo medications.
/// Called by <see cref="DatabaseInitializer"/> after migrations, in Development, Testing and IntegrationTests.
/// </remarks>
public static class DynamicDataSeeder
{
    public static async Task SeedAsync(DatabaseContext context)
    {
        // Šema baze se ne kreira ovdje: DatabaseInitializer prije seed-a pokreće migracije
        // (SQL Server) ili EnsureCreated (InMemory baza u testovima).

        await SeedUsersAsync(context);

        // Polica (#6): demo manufacturers. Dosage forms and write-off reasons are reference data and come
        // with the migration (StaticDataSeeder); manufacturers are business data, so only demo rows are here.
        await SeedManufacturersAsync(context);

        // Polica (#7): demo pharmacies. Needs the cities, which already exist (migration / EnsureCreated).
        await SeedPharmaciesAsync(context);

        // Polica (#8): put the demo manager and pharmacists into a pharmacy. Runs after BOTH users and pharmacies
        // exist, and also on a database created before #8 (where the users already exist without a pharmacy).
        await AssignDemoStaffToPharmacyAsync(context);

        // Polica (#9): demo suppliers. Needs the cities, like the pharmacies.
        await SeedSuppliersAsync(context);

        // Polica (#10): demo medications. Needs the manufacturers (seeded above) and the dosage forms (migration).
        await SeedMedicationsAsync(context);
    }

    /// <summary>
    /// Polica (#10): ten demo medications, so the catalog has data to search, filter and sort: three of them in the
    /// ATC group N02 (analgesics), prescription and OTC ones, and every seeded dosage form. Generic names (INN) and
    /// their real WHO ATC codes; the pairing with a manufacturer is demo data. Runs only while the table is empty.
    /// The full demo set (about 30, with batches and stock) comes in #22.
    /// </summary>
    /// <remarks>
    /// Manufacturers are found by NAME, not by Id: they are demo rows (SeedManufacturersAsync), so their Ids depend on
    /// the database, and the administrator may have changed or deleted some. A medication whose manufacturer is
    /// missing is skipped. Dosage form Ids are fixed (StaticDataSeeder.SeedDosageForms: 1 Tableta, 2 Kapsula,
    /// 3 Sirup, 4 Mast, 5 Injekcija).
    /// </remarks>
    private static async Task SeedMedicationsAsync(DatabaseContext context)
    {
        if (await context.Medications.AnyAsync())
            return;

        var manufacturerIds = await context.Manufacturers.ToDictionaryAsync(x => x.Name, x => x.Id);

        // (name, ATC, strength, pack size, prescription only, min stock in packs, manufacturer, dosage form Id)
        var demo = new (string Name, string Atc, string Strength, int Pack, bool Rx, int Min, string Manufacturer, int Form)[]
        {
            ("Paracetamol", "N02BE01", "500 mg", 20, false, 20, "Bosnalijek", 1),
            ("Paracetamol", "N02BE01", "120 mg/5 ml", 1, false, 5, "Hemofarm", 3),
            ("Acetilsalicilna kiselina", "N02BA01", "500 mg", 20, false, 10, "Bosnalijek", 1),
            ("Ibuprofen", "M01AE01", "400 mg", 30, false, 15, "Galenika", 1),
            ("Diklofenak", "M02AA15", "10 mg/g", 1, false, 5, "Belupo", 4),
            ("Amoksicilin", "J01CA04", "500 mg", 16, true, 10, "Pliva", 2),
            ("Azitromicin", "J01FA10", "500 mg", 3, true, 5, "Pliva", 1),
            ("Ceftriakson", "J01DD04", "1 g", 1, true, 0, "Galenika", 5),
            ("Atorvastatin", "C10AA05", "20 mg", 30, true, 10, "Krka", 1),
            ("Metformin", "A10BA02", "850 mg", 30, true, 10, "Hemofarm", 1)
        };

        foreach (var m in demo)
        {
            if (!manufacturerIds.TryGetValue(m.Manufacturer, out var manufacturerId))
                continue;

            context.Medications.Add(new MedicationEntity
            {
                Name = m.Name,
                AtcCode = m.Atc,
                Strength = m.Strength,
                PackSize = m.Pack,
                IsPrescriptionOnly = m.Rx,
                MinStockLevel = m.Min,
                ManufacturerId = manufacturerId,
                DosageFormId = m.Form,
                IsActive = true
            });
        }

        await context.SaveChangesAsync();
        Console.WriteLine("✅ Dynamic seed: demo medications added.");
    }

    /// <summary>
    /// Polica (#9): two demo suppliers, so the supplier list has data and the duplicate-JIB check can be tried
    /// (type 4200000000012 on the supplier form). Runs only while the table is empty (restart-safe, keeps the
    /// administrator's own changes). The full demo set comes in #22.
    /// </summary>
    /// <remarks>
    /// The names are made up and the JIBs are placeholders (4 + twelve digits, the shape of a company JIB in BiH),
    /// not the numbers of real companies. CityId values are the fixed Ids from StaticDataSeeder.SeedCities
    /// (1 = Sarajevo, 3 = Tuzla).
    /// </remarks>
    private static async Task SeedSuppliersAsync(DatabaseContext context)
    {
        if (await context.Suppliers.AnyAsync())
            return;

        context.Suppliers.AddRange(
            new SupplierEntity
            {
                Name = "Medica Distribucija d.o.o.",
                TaxNumber = "4200000000012",
                Email = "narudzbe@medica-distribucija.local",
                Phone = "+387 33 555 100",
                Address = "Industrijska 5",
                CityId = 1,
                IsActive = true
            },
            new SupplierEntity
            {
                Name = "Farmalogistika d.o.o.",
                TaxNumber = "4200000000029",
                Email = "prodaja@farmalogistika.local",
                Phone = "+387 35 555 200",
                Address = "Bosne Srebrene 40",
                CityId = 3,
                IsActive = true
            });

        await context.SaveChangesAsync();
        Console.WriteLine("✅ Dynamic seed: demo suppliers added.");
    }

    /// <summary>
    /// Polica (#8): since #8 a manager and a pharmacist must belong to a pharmacy, but the demo users were created
    /// before PharmacyId existed. This step assigns every manager and pharmacist that has NO pharmacy to AP-01:
    /// the demo manager (manager@polica.local), the demo pharmacist (employee@polica.local) and the starter's
    /// "string" (Swagger) and "test" accounts. So AP-01 has a manager on the pharmacy list, and the manager and
    /// pharmacist can open their own pharmacy (GET api/pharmacies/{id}).
    /// </summary>
    /// <remarks>
    /// Restart-safe: only users with PharmacyId = NULL are touched, so it never undoes an assignment the
    /// administrator made, and after the first run it finds nothing to do. Through the employee screen a manager or
    /// pharmacist can never get a NULL pharmacy (validator), so only these old rows match.
    /// Only ONE manager is assigned per pharmacy (the unique index allows one active manager); any other manager
    /// without a pharmacy is left as it is for the administrator to place.
    /// </remarks>
    private static async Task AssignDemoStaffToPharmacyAsync(DatabaseContext context)
    {
        var pharmacy = await context.Pharmacies.FirstOrDefaultAsync(x => x.Code == "AP-01");

        // The administrator changed or removed AP-01: do not guess another pharmacy.
        if (pharmacy is null)
            return;

        var staffWithoutPharmacy = await context.Users
            .Where(x => !x.IsAdmin && (x.IsManager || x.IsEmployee) && x.PharmacyId == null)
            .OrderBy(x => x.Id)
            .ToListAsync();

        if (staffWithoutPharmacy.Count == 0)
            return;

        var pharmacyHasManager = await context.Users
            .AnyAsync(x => x.PharmacyId == pharmacy.Id && x.IsManager && x.IsEnabled);

        foreach (var user in staffWithoutPharmacy)
        {
            if (user.IsManager)
            {
                if (pharmacyHasManager)
                    continue; // a second active manager would break IX_Users_PharmacyId_OneActiveManager

                pharmacyHasManager = true;
            }

            user.PharmacyId = pharmacy.Id;
        }

        await context.SaveChangesAsync();
        Console.WriteLine("✅ Dynamic seed: demo staff assigned to AP-01.");
    }

    /// <summary>
    /// Polica (#7): three demo pharmacies, so the pharmacy list has data, the duplicate-code check can be tried
    /// (e.g. "ap-01"), and the employee screen in #8 has pharmacies to assign the demo manager and pharmacist to.
    /// Runs only while the table is empty (restart-safe, keeps the administrator's own changes).
    /// The full demo set (stock, orders, dates relative to today) comes in #22.
    /// </summary>
    /// <remarks>
    /// CityId values are the fixed Ids from StaticDataSeeder.SeedCities (1 = Sarajevo, 5 = Mostar, 3 = Tuzla).
    /// </remarks>
    private static async Task SeedPharmaciesAsync(DatabaseContext context)
    {
        if (await context.Pharmacies.AnyAsync())
            return;

        context.Pharmacies.AddRange(
            new PharmacyEntity
            {
                Code = "AP-01",
                Name = "Apoteka Centar",
                Address = "Ferhadija 12",
                Phone = "+387 33 200 101",
                CityId = 1,
                IsActive = true
            },
            new PharmacyEntity
            {
                Code = "AP-02",
                Name = "Apoteka Stari most",
                Address = "Kralja Tomislava 5",
                Phone = "+387 36 200 202",
                CityId = 5,
                IsActive = true
            },
            new PharmacyEntity
            {
                Code = "AP-03",
                Name = "Apoteka Kapija",
                Address = "Turalibegova 20",
                Phone = "+387 35 200 303",
                CityId = 3,
                IsActive = true
            });

        await context.SaveChangesAsync();
        Console.WriteLine("✅ Dynamic seed: demo pharmacies added.");
    }

    /// <summary>
    /// Polica (#6): a few real manufacturers from the region, so the code list screen and, later, the medication
    /// form (#10) have something to show in Development and Testing. Runs only while the table is empty,
    /// so restarting the API does not add them twice and the administrator's own changes are kept.
    /// </summary>
    private static async Task SeedManufacturersAsync(DatabaseContext context)
    {
        if (await context.Manufacturers.AnyAsync())
            return;

        context.Manufacturers.AddRange(
            new ManufacturerEntity { Name = "Bosnalijek", Country = "Bosna i Hercegovina" },
            new ManufacturerEntity { Name = "Hemofarm", Country = "Srbija" },
            new ManufacturerEntity { Name = "Galenika", Country = "Srbija" },
            new ManufacturerEntity { Name = "Pliva", Country = "Hrvatska" },
            new ManufacturerEntity { Name = "Belupo", Country = "Hrvatska" },
            new ManufacturerEntity { Name = "Krka", Country = "Slovenija" });

        // CreatedAtUtc is filled in by DatabaseContext.ApplyAuditAndSoftDelete.
        await context.SaveChangesAsync();
        Console.WriteLine("✅ Dynamic seed: demo manufacturers added.");
    }

    private static async Task SeedUsersAsync(DatabaseContext context)
    {
        if (await context.Users.AnyAsync())
            return;

        var hasher = new PasswordHasher<MarketUserEntity>();

        var admin = new MarketUserEntity
        {
            Firstname = "Admin",
            Lastname = "Polica",
            Email = "admin@polica.local",
            PasswordHash = hasher.HashPassword(null!, "Admin123!"),
            Address = "Maršala Tita 1",
            City = "Sarajevo",
            IsAdmin = true,
            IsManager = false,
            IsEmployee = false,
            IsEnabled = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var manager = new MarketUserEntity
        {
            Firstname = "Manager",
            Lastname = "Polica",
            Email = "manager@polica.local",
            PasswordHash = hasher.HashPassword(null!, "Manager123!"),
            Address = "Ferhadija 12",
            City = "Sarajevo",
            IsAdmin = false,
            IsManager = true,
            IsEmployee = false,
            IsEnabled = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var employee = new MarketUserEntity
        {
            Firstname = "Employee",
            Lastname = "Polica",
            Email = "employee@polica.local",
            PasswordHash = hasher.HashPassword(null!, "Employee123!"),
            Address = "Kralja Tvrtka 5",
            City = "Zenica",
            IsAdmin = false,
            IsManager = false,
            IsEmployee = true,
            IsEnabled = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var dummyForSwagger = new MarketUserEntity
        {
            Firstname = "Swagger",
            Lastname = "Demo",
            Email = "string",
            PasswordHash = hasher.HashPassword(null!, "string"),
            Address = "Zmaja od Bosne 8",
            City = "Sarajevo",
            IsAdmin = false,
            IsManager = false,
            IsEmployee = true,
            IsEnabled = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var dummyForTests = new MarketUserEntity
        {
            Firstname = "Test",
            Lastname = "User",
            Email = "test",
            PasswordHash = hasher.HashPassword(null!, "test123"),
            Address = "Titova 3",
            City = "Tuzla",
            IsAdmin = false,
            IsManager = false,
            IsEmployee = true,
            IsEnabled = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        context.Users.AddRange(
            admin,
            manager,
            employee,
            dummyForSwagger,
            dummyForTests
        );

        await context.SaveChangesAsync();
        Console.WriteLine("✅ Dynamic seed: demo users added.");
    }
}
