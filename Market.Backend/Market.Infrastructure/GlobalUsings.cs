global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
global using Market.Domain.Entities.Identity;
// Polica (#6): code list entities (Manufacturer, DosageForm, WriteOffReason) for DbSets, configurations and seeders
global using Market.Domain.Entities.CodeLists;
// Polica (#7): PharmacyEntity for its DbSet, configuration and the demo seeder (City is in CodeLists above)
global using Market.Domain.Entities.Pharmacies;
// Polica (#9): SupplierEntity for its DbSet, configuration and the demo seeder
global using Market.Domain.Entities.Suppliers;
// Polica (#10): MedicationEntity for its DbSet, configuration and the demo seeder
global using Market.Domain.Entities.Medications;
// Polica (#11): AppSettingsEntity for its DbSet and configuration
global using Market.Domain.Entities.Settings;
// Polica (#12): PurchaseOrderEntity and PurchaseOrderItemEntity for their DbSets and configurations
global using Market.Domain.Entities.PurchaseOrders;
global using Microsoft.AspNetCore.Identity;