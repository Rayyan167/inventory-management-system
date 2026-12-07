// dashboard.js - index.html
// Loads GET /api/dashboard and draws the stat cards, the low-stock list and the recent movements.

renderNavbar("dashboard");
loadDashboard();

async function loadDashboard() {
    const content = document.getElementById("dashboardContent");
    content.innerHTML = loadingHtml("Loading dashboard...");

    try {
        const dashboard = await api.getDashboard();
        content.innerHTML = `
            ${renderStatCards(dashboard)}
            <div class="row g-4 mt-1">
                <div class="col-lg-5">${renderLowStockCard(dashboard)}</div>
                <div class="col-lg-7">${renderRecentMovementsCard(dashboard.recentMovements)}</div>
            </div>`;
    } catch (error) {
        content.innerHTML = "";
        showError("alertContainer", error);
    }
}

function statCard(label, value, extraClass = "", link = "") {
    const inner = `
        <div class="card stat-card h-100 ${extraClass}">
            <div class="card-body">
                <div class="stat-label">${label}</div>
                <div class="stat-value">${value}</div>
            </div>
        </div>`;
    return `<div class="col-6 col-md-4 col-xl-2">${link ? `<a href="${link}" class="text-decoration-none text-reset">${inner}</a>` : inner}</div>`;
}

function renderStatCards(dashboard) {
    return `
        <div class="row g-3">
            ${statCard("Products", formatNumber(dashboard.totalProducts), "", "products.html")}
            ${statCard("Categories", formatNumber(dashboard.totalCategories), "", "categories.html")}
            ${statCard("Units in stock", formatNumber(dashboard.totalInventoryUnits))}
            ${statCard("Stock value", formatMoney(dashboard.totalInventoryValue))}
            ${statCard("Low stock", formatNumber(dashboard.lowStockCount), dashboard.lowStockCount > 0 ? "stat-warning" : "", "low-stock.html")}
            ${statCard("Out of stock", formatNumber(dashboard.outOfStockCount), dashboard.outOfStockCount > 0 ? "stat-danger" : "", "low-stock.html")}
        </div>`;
}

function renderLowStockCard(dashboard) {
    let body;
    if (dashboard.lowStockProducts.length === 0) {
        body = emptyStateHtml("All products are above their minimum stock level.");
    } else {
        body = `<ul class="list-group list-group-flush">
            ${dashboard.lowStockProducts.map(p => `
                <li class="list-group-item d-flex justify-content-between align-items-center gap-2">
                    <div>
                        <a href="product-details.html?id=${p.id}" class="fw-semibold">${escapeHtml(p.name)}</a>
                        <div class="sku">${escapeHtml(p.sku)}</div>
                    </div>
                    <div class="text-end">
                        ${stockBadge(p)}
                        <div class="small text-secondary">${formatNumber(p.stockQuantity)} / min ${formatNumber(p.minimumStockThreshold)}</div>
                    </div>
                </li>`).join("")}
        </ul>`;
    }

    return `
        <div class="card h-100">
            <div class="card-header d-flex justify-content-between align-items-center">
                <span>Needs restocking</span>
                <a href="low-stock.html" class="small">View all (${formatNumber(dashboard.lowStockCount)})</a>
            </div>
            ${body}
        </div>`;
}

function renderRecentMovementsCard(movements) {
    let body;
    if (movements.length === 0) {
        body = emptyStateHtml("No stock movements yet.");
    } else {
        body = `<div class="table-responsive">
            <table class="table table-sm table-hover mb-0">
                <thead><tr><th>When</th><th>Product</th><th>Type</th><th class="text-end">Qty</th><th class="text-end">Stock after</th></tr></thead>
                <tbody>
                    ${movements.map(m => `
                        <tr>
                            <td class="small text-nowrap">${formatDateTime(m.createdAt)}</td>
                            <td><a href="product-details.html?id=${m.productId}">${escapeHtml(m.productName)}</a></td>
                            <td>${movementTypeBadge(m.type)}</td>
                            <td class="text-end ${m.type === "StockIn" ? "qty-in" : "qty-out"}">${signedQuantity(m)}</td>
                            <td class="text-end">${formatNumber(m.newQuantity)}</td>
                        </tr>`).join("")}
                </tbody>
            </table>
        </div>`;
    }

    return `
        <div class="card h-100">
            <div class="card-header">Recent stock movements</div>
            ${body}
        </div>`;
}
