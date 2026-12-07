// products.js - products.html
// Product list. All searching, filtering, sorting and paging is done by the API (GET /api/products),
// this page only builds the query string and draws the result.

renderNavbar("products");
showFlashMessage("flashContainer"); // e.g. "Product ... was deleted." after a redirect

const filterForm = document.getElementById("filterForm");
const searchInput = document.getElementById("searchInput");
const categoryFilter = document.getElementById("categoryFilter");
const sortSelect = document.getElementById("sortSelect");
const lowStockOnly = document.getElementById("lowStockOnly");
const pageSizeSelect = document.getElementById("pageSizeSelect");

let currentPage = 1;

// Lets other pages link here with a filter already applied, e.g. products.html?categoryId=3
const initialParams = new URLSearchParams(window.location.search);
lowStockOnly.checked = initialParams.get("lowStockOnly") === "true";

initialise();

async function initialise() {
    try {
        const categories = await api.getCategories();
        fillCategorySelect(categoryFilter, categories, "All categories", initialParams.get("categoryId") || "");
    } catch (error) {
        showError("alertContainer", error);
    }
    await loadProducts();
}

function buildQuery() {
    const [sortBy, sortDirection] = sortSelect.value.split(":");
    const query = new URLSearchParams({
        sortBy: sortBy,
        sortDirection: sortDirection,
        page: currentPage,
        pageSize: pageSizeSelect.value
    });

    const search = searchInput.value.trim();
    if (search) {
        query.set("search", search);
    }
    if (categoryFilter.value) {
        query.set("categoryId", categoryFilter.value);
    }
    if (lowStockOnly.checked) {
        query.set("lowStockOnly", "true");
    }
    return query;
}

async function loadProducts() {
    const table = document.getElementById("productsTable");
    table.innerHTML = loadingHtml("Loading products...");
    clearAlert("alertContainer");

    try {
        const result = await api.getProducts(buildQuery());
        table.innerHTML = renderTable(result.items);
        renderPagination("pagination", result, page => {
            currentPage = page;
            loadProducts();
        });

        // Clicking a row opens the product.
        table.querySelectorAll("tr[data-id]").forEach(row => {
            row.addEventListener("click", () => {
                window.location.href = `product-details.html?id=${row.dataset.id}`;
            });
        });
    } catch (error) {
        table.innerHTML = "";
        document.getElementById("pagination").innerHTML = "";
        showError("alertContainer", error);
    }
}

function renderTable(products) {
    if (products.length === 0) {
        return emptyStateHtml("No products match your filters.");
    }

    return `<div class="table-responsive">
        <table class="table table-hover table-clickable mb-0">
            <thead>
                <tr>
                    <th>Product</th>
                    <th>Category</th>
                    <th class="text-end">Unit price</th>
                    <th class="text-end">Stock</th>
                    <th class="text-end d-none d-md-table-cell">Min.</th>
                    <th>Status</th>
                </tr>
            </thead>
            <tbody>
                ${products.map(p => `
                    <tr data-id="${p.id}">
                        <td>
                            <a href="product-details.html?id=${p.id}" class="fw-semibold">${escapeHtml(p.name)}</a>
                            <div class="sku">${escapeHtml(p.sku)}</div>
                        </td>
                        <td>${escapeHtml(p.categoryName)}</td>
                        <td class="text-end">${formatMoney(p.unitPrice)}</td>
                        <td class="text-end fw-semibold">${formatNumber(p.stockQuantity)}</td>
                        <td class="text-end d-none d-md-table-cell text-secondary">${formatNumber(p.minimumStockThreshold)}</td>
                        <td>${stockBadge(p)}</td>
                    </tr>`).join("")}
            </tbody>
        </table>
    </div>`;
}

// Any filter change starts again from page 1.
function reloadFromFirstPage() {
    currentPage = 1;
    loadProducts();
}

filterForm.addEventListener("submit", event => {
    event.preventDefault(); // stop the browser from reloading the page
    reloadFromFirstPage();
});
[categoryFilter, sortSelect, lowStockOnly, pageSizeSelect].forEach(element =>
    element.addEventListener("change", reloadFromFirstPage));

document.getElementById("clearFilters").addEventListener("click", () => {
    filterForm.reset();
    reloadFromFirstPage();
});
