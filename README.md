# StockKeeper – Inventory Management System

A full-stack inventory management web application. You manage **products** and **categories**, receive goods with **stock-in**, ship goods with **stock-out**, and every change to a product's stock is written to an append-only **stock movement history**. The system guarantees that stock can **never go negative**, that the product update and its movement record are saved **in one database transaction**, and that **two simultaneous stock-outs cannot oversell** the same units.

Built with **ASP.NET Core Web API (.NET 10)**, **Entity Framework Core**, **PostgreSQL**, **Swagger** and a **vanilla JavaScript + Bootstrap 5** frontend. Covered by **63 xUnit tests**.

---

## Screenshots

Captured from the app running locally against PostgreSQL 19 with its built-in sample data.

| Dashboard | Product details (stock in / out + history) |
|-----------|--------------------------------------------|
| ![Dashboard](docs/screenshots/dashboard.png) | ![Product details](docs/screenshots/product-details.png) |

| Product list (search, filter, sort, paging) | Low stock |
|---------------------------------------------|-----------|
| ![Products](docs/screenshots/products.png) | ![Low stock](docs/screenshots/low-stock.png) |

---

## Features

**Stock control (the core of the project)**
- `POST /api/products/{id}/stock-in` and `POST /api/products/{id}/stock-out` with a quantity (> 0) and an optional note
- Stock-out is rejected with **409 Conflict** and a clear message when there is not enough stock – stock can never become negative
- Every change creates a `StockMovement` (type, quantity, previous quantity, new quantity, note, time), saved **in the same transaction** as the product update
- **Optimistic concurrency** on the product row (PostgreSQL `xmin` system column) plus a small retry loop: two simultaneous stock-outs cannot both use the same units
- A database **CHECK constraint** (`StockQuantity >= 0`) as a last line of defence
- Opening stock on product creation is recorded as an "Opening stock" movement, so the history always explains the current quantity
- Editing a product (PUT) **never** changes its stock
- Movement history per product, newest first, paginated
- Movements are append-only: there is no endpoint to edit or delete them, and a product that has movements cannot be deleted (409)

**Products**
- Create, view, edit, delete
- Unique SKU (case-insensitive, stored in upper case) → 409 on duplicates
- Validation: name required, price / stock / threshold not negative, price with at most 2 decimals, category must exist
- Listing with search (name or SKU), category filter, "low stock only", sort by name / price / stock / created date (asc/desc), pagination with metadata – all done in SQL

**Categories**
- Create, view, edit, delete; unique names
- Deleting a category that still has products → 409 with an explanation (foreign key is `Restrict`)

**Low stock & dashboard**
- `GET /api/products/low-stock`: every product with stock ≤ its minimum threshold, most urgent first
- `GET /api/dashboard`: total products, categories, units, stock value, low-stock count, out-of-stock count, the 5 most urgent low-stock products and the 10 latest movements

**Quality**
- Central exception middleware → consistent `ProblemDetails` JSON for 400 / 404 / 409 / 500
- Swagger UI documents every endpoint (with XML comments)
- Frontend: loading spinners, success/error alerts, client-side form validation, delete confirmations, responsive navigation, HTML-escaping of all user text
- No secrets in the repository: the connection string comes from user-secrets or an environment variable

---

## Technology stack

| Layer | Technology |
|-------|------------|
| Backend | ASP.NET Core Web API, .NET 10, C# |
| Data access | Entity Framework Core 10 (code-first migrations) |
| Database | PostgreSQL (Npgsql provider 10.0.4) |
| API docs | Swagger / OpenAPI (Swashbuckle 10.3.1) |
| Frontend | HTML, CSS, vanilla JavaScript, Bootstrap 5.3.3 (CDN) |
| Tests | xUnit, `WebApplicationFactory`, EF Core InMemory provider |

No React, no MediatR/CQRS, no repository pattern, no microservices – services are plain classes registered with `AddScoped`.

---

## Project structure

```
InventoryManagementSystem/
├── InventoryManagementSystem.sln
├── dotnet-tools.json              # pins dotnet-ef 10.0.15 as a local tool
├── src/Inventory.Api/             # the Web API + the frontend (wwwroot)
│   ├── Controllers/  Data/  DTOs/  Exceptions/  Middleware/  Migrations/  Models/  Services/
│   └── wwwroot/                   # HTML pages, css/, js/
└── tests/Inventory.Tests/         # xUnit integration + unit tests
```

---

## Getting started (Windows, PowerShell)

> **Important:** every command below is run from **inside the project folder** `InventoryManagementSystem` (the folder that contains `InventoryManagementSystem.sln`), not from its parent folder. If you see `Cannot find path ...\src\...`, you are in the wrong folder.

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download) – check with `dotnet --version`
- [PostgreSQL](https://www.postgresql.org/download/) 14 or newer, and the password of a user that can create databases (usually `postgres`)

### 1. Go to the project folder

```powershell
cd "C:\path\to\InventoryManagementSystem"
```

### 2. Restore packages and the `dotnet-ef` tool

```powershell
dotnet restore
```

```powershell
dotnet tool restore
```

### 3. Store the connection string as a user secret (never in a committed file)

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=inventory_db;Username=postgres;Password=YOUR_PASSWORD" --project src/Inventory.Api
```

(`src/Inventory.Api/appsettings.Example.json` shows the format. Alternatively set the environment variable `ConnectionStrings__DefaultConnection`.)

### 4. Create the database and tables

```powershell
dotnet ef database update --project src/Inventory.Api
```

This creates the `inventory_db` database (if your user may create databases) and applies the `InitialCreate` migration.

### 5. Run the app

```powershell
dotnet run --project src/Inventory.Api --launch-profile http
```

- Frontend: <http://localhost:5090>
- Swagger UI: <http://localhost:5090/swagger>

In Development the app fills an **empty** database with sample categories, products and movements (`"SeedSampleData": true` in `appsettings.Development.json`).

---

## Running the tests

```powershell
dotnet test
```

**63 tests, all passing.** The tests start the real API in memory with `WebApplicationFactory` and replace PostgreSQL with EF Core's InMemory provider, so **no database is needed**. They cover product/category CRUD and validation, duplicate SKUs, PUT not changing stock, deleting rules, stock-in, stock-out, insufficient stock, zero/negative quantities, previous/new quantities in the history, low-stock detection, filtering, sorting, pagination and the dashboard totals. Service-level unit tests simulate a concurrency conflict to prove that a losing stock-out re-reads fresh data and cannot oversell.

The InMemory provider has no real transactions, unique indexes, CHECK constraints or `xmin`, so those database-level guarantees are **not** exercised by the automated tests.

---

## API overview

| Method | Route | Description |
|--------|-------|-------------|
| GET | `/api/categories` | List categories with product counts |
| GET | `/api/categories/{id}` | One category |
| POST | `/api/categories` | Create category |
| PUT | `/api/categories/{id}` | Update category |
| DELETE | `/api/categories/{id}` | Delete category (409 if it has products) |
| GET | `/api/products` | Search / filter / sort / paginate products |
| GET | `/api/products/low-stock` | Products at or below their threshold |
| GET | `/api/products/{id}` | One product |
| POST | `/api/products` | Create product (optional opening stock) |
| PUT | `/api/products/{id}` | Update product details (never stock) |
| DELETE | `/api/products/{id}` | Delete product (409 if it has stock history) |
| POST | `/api/products/{id}/stock-in` | Add stock |
| POST | `/api/products/{id}/stock-out` | Remove stock (409 if insufficient) |
| GET | `/api/products/{id}/stock-movements` | Movement history (paginated) |
| GET | `/api/dashboard` | Dashboard summary |

Full request/response schemas are in Swagger UI at <http://localhost:5090/swagger>.

---

## Future work

- Soft delete / archiving of products, so discontinued items can be hidden while keeping their history
- Authentication and roles (e.g. only managers may edit prices)
- Multiple warehouses / locations (stock per product per location, transfers between locations)
- Stock adjustments and stocktake corrections as their own movement type, with a reason code
- Purchase orders and sales orders that create movements automatically
- Idempotency keys on stock-in / stock-out so a retried HTTP request is not applied twice
- CSV export and reports (stock value over time, fastest-moving products)
- Integration tests against a real PostgreSQL instance (e.g. Testcontainers) to cover transactions, constraints and `xmin`
- Docker Compose for the API + PostgreSQL, and a CI pipeline (GitHub Actions)

---

## License

MIT – free to use for learning.
