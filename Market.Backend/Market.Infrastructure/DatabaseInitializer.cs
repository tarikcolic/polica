using Market.Application.Abstractions;
using Market.Infrastructure.Database;
using Market.Infrastructure.Database.Seeders;
using Market.Shared.Constants;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Market.Infrastructure;

public static class DatabaseInitializer
{
    /// <summary>
    /// Centralized migration and seeding.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, IHostEnvironment env)
    {
        await using var scope = services.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<DatabaseContext>();

        if (env.IsIntegrationTests())
        {
            // In-memory database: no migrations, the schema is created from the model
            await ctx.Database.EnsureCreatedAsync();
            await DynamicDataSeeder.SeedAsync(ctx);
            return;
        }

        // SQL Server: applies pending migrations (same as "dotnet ef database update")
        await ctx.Database.MigrateAsync();

        // Demo data (the accounts from README) in Development and Testing, never in Production
        if (env.IsDevelopment() || env.IsTesting())
        {
            await DynamicDataSeeder.SeedAsync(ctx);

            // Polica (#22): the full demo scenario (stock, a year of orders, 60 days of dispenses, transfers,
            // write-offs), only into an empty database. Not in the integration tests above: their shared InMemory
            // database keeps the small base set of DynamicDataSeeder.
            var sp = scope.ServiceProvider;
            await DemoDataSeeder.SeedAsync(
                sp.GetRequiredService<DbContextOptions<DatabaseContext>>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IPurchaseOrderNumberGenerator>(),
                sp.GetRequiredService<IDispenseNumberGenerator>());
        }
    }
}
