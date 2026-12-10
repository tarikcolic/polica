// ================================================
// Global using directives — shared across all feature modules
// ================================================

global using MediatR;
global using FluentValidation;
global using Market.Application.Abstractions;
global using Market.Application.Common;
global using Microsoft.EntityFrameworkCore;
global using System.Text.Json.Serialization;
global using Market.Application.Common.Exceptions;
global using Market.Domain.Entities.Identity;
// Polica (#6): code list entities (Manufacturer, DosageForm, WriteOffReason) used by the CodeLists handlers
global using Market.Domain.Entities.CodeLists;
// Polica (#7): PharmacyEntity used by the Pharmacies handlers (CityEntity is in CodeLists above)
global using Market.Domain.Entities.Pharmacies;
// Polica (#9): SupplierEntity used by the Suppliers handlers
global using Market.Domain.Entities.Suppliers;
// Polica (#10): MedicationEntity used by the Medications handlers and the code list in-use checks
global using Market.Domain.Entities.Medications;
// Polica (#11): AppSettingsEntity used by the settings service and handlers
global using Market.Domain.Entities.Settings;
// Polica (#12): purchase order entities, the status enum and PurchaseOrderLine used by the PurchaseOrders handlers
global using Market.Domain.Entities.PurchaseOrders;
// Polica (#13): Batch, StockItem, StockMovement and StockCost used by the goods receipt handler
global using Market.Domain.Entities.Stock;
// Polica (#15): Dispense, DispenseItem and DispenseType used by the Dispensing handlers
global using Market.Domain.Entities.Dispensing;
// Polica (#18): StockTransferEntity and its status enum used by the Transfers handlers
global using Market.Domain.Entities.Transfers;
// Polica (#20): WriteOffEntity and its status enum used by the WriteOffs handlers
global using Market.Domain.Entities.WriteOffs;
global using Microsoft.AspNetCore.Identity;