// low-stock.js - low-stock.html
// Lists GET /api/products/low-stock: every product with stock <= its minimum threshold.

renderNavbar("low-stock");
loadLowStock();

document.getElementById("refreshButton").addEventListener("click", loadLowStock);

async function loadLowStock() {
    const table = document.getElementById("lowStockTable");
    table.innerHTML = loadingHtml("Loading low-stock products...");
    clearAlert("alertContainer");

    try {
        const products = await api.getLowStockProducts();
        table.innerHTML = renderTable(products);
    } catch (error) {
        table.innerHTML = "";
        showError("alertContainer", error);
    }
}

function renderTable(products) {
    if (products.length === 0) {
        return emptyStateHtml("Good news: every product is above its minimum stock level.");
    }

    return `<div class="table-responsive">
        <table class="table table-hover mb-0">
            <thead>
                <tr>
                    <th>Product</th><th>Category</th>
                    <th class="text-end">Stock</th><th class="text-end">Minimum</th>
                    <th class="text-end">Shortfall</th><th>Status</th><th></th>
                </tr>
            </thead>
            <tbody>
                ${products.map(p => `
                    <tr>
                        <td>
                            <a href="product-details.html?id=${p.id}" class="fw-semibold">${escapeHtml(p.name)}</a>
                            <div class="sku">${escapeHtml(p.sku)}</div>
                        </td>
                        <td>${escapeHtml(p.categoryName)}</td>
                        <td class="text-end fw-semibold">${formatNumber(p.stockQuantity)}</td>
                        <td class="text-end">${formatNumber(p.minimumStockThreshold)}</td>
                        <td class="text-end text-secondary">${formatNumber(p.minimumStockThreshold - p.stockQuantity)}</td>
                        <td>${stockBadge(p)}</td>
                        <td class="text-end"><a href="product-details.html?id=${p.id}" class="btn btn-sm btn-success">Restock</a></td>
                    </tr>`).join("")}
            </tbody>
        </table>
    </div>`;
}
