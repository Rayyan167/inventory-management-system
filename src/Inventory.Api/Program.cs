using System.Reflection;
using System.Text.Json.Serialization;
using Inventory.Api.Data;
using Inventory.Api.Middleware;
using Inventory.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

// Program.cs is the entry point. It has two halves:
//   1. Register services in the dependency injection (DI) container (builder.Services...).
//   2. Build the app and configure the HTTP request pipeline (app.Use...).

var builder = WebApplication.CreateBuilder(args);

// ---------- 1. Configuration ----------

// Read from appsettings.json, appsettings.{Environment}.json, user secrets (Development only)
// and environment variables, in that order (later sources win).
// The connection string is deliberately NOT in appsettings.json, so no password is ever committed.
string? connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not set. Set it with: " +
        "dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"Host=localhost;Port=5432;Database=inventory_db;Username=postgres;Password=<your password>\" " +
        "or the environment variable ConnectionStrings__DefaultConnection. See README.md.");
}

// ---------- 2. Services (dependency injection) ----------

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Send and receive enums as text ("StockIn") instead of numbers (0).
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// EF Core + PostgreSQL. AddDbContext registers AppDbContext as "scoped": one instance per HTTP request.
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

// Our services: concrete classes, scoped (one per request), because they use the scoped AppDbContext.
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<DashboardService>();

// Swagger / OpenAPI: interactive API documentation at /swagger (Development only).
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Inventory Management System API",
        Version = "v1",
        Description = "Products, categories and transactional stock-in / stock-out with full movement history."
    });

    // Show the /// <summary> comments from the controllers and DTOs in Swagger UI.
    string xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, xmlFile));
});

// ---------- 3. HTTP request pipeline (order matters!) ----------

var app = builder.Build();

// First, so it catches exceptions from everything registered after it.
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Serve the frontend (HTML/CSS/JS) from wwwroot. "/" serves wwwroot/index.html (the dashboard).
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();

// Optional demo data for an empty database (true in appsettings.Development.json).
if (app.Configuration.GetValue<bool>("SeedSampleData"))
{
    await SampleDataSeeder.SeedAsync(app.Services);
}

app.Run();

// Makes the auto-generated Program class visible to the test project (WebApplicationFactory<Program>).
public partial class Program
{
}
