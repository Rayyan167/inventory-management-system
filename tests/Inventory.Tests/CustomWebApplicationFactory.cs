using Inventory.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Inventory.Tests;

/// <summary>
/// Starts the real API (Program.cs) in memory. Requests made with CreateClient() go through the
/// full pipeline: middleware, model validation, controllers, services and EF Core.
///
/// The only difference from production: PostgreSQL is swapped for EF Core's in-memory database,
/// so the tests run without a database server. (Limitations of that are listed in DOCUMENTATION.md:
/// no real transactions, no unique indexes, no CHECK constraints, no xmin concurrency.)
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    // Each factory instance (one per test class) gets its own empty database.
    private readonly string _databaseName = "InventoryTests_" + Guid.NewGuid();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // Program.cs refuses to start without a connection string. It is never used:
        // the PostgreSQL registration is replaced below.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=not-used-in-tests");

        builder.ConfigureTestServices(services =>
        {
            // EF Core 10 registers the provider through BOTH of these; remove both,
            // otherwise Npgsql and InMemory would be configured at the same time.
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

            services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(_databaseName));
        });
    }
}
