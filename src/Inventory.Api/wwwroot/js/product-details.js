// product-details.js - product-details.html?id=5
// Shows one product, the stock-in / stock-out forms and the paginated movement history.

renderNavbar("products");

const productId = getIdFromQueryString();
const MOVEMENTS_PAGE_SIZE = 10;
let movementsPage = 1;
let currentProduct = null;

showFlashMessage("alertContainer");

if (productId === null) {
    showAlert("alertContainer", "No product selected. Go back to the product list and choose one.");
} else {
    loadPage();
}

async function loadPage() {
    document.getElementById("productLoading").innerHTML = loadingHtml("Loading product...");
    try {
        const product = await api.getProduct(productId);
        renderProduct(product);
        document.getElementById("productContent").hidden = false;
        await loadMovements();
    } catch (error) {
        showError("alertContainer", error);
    } finally {
        document.getElementById("productLoading").innerHTML = "";
    }
}

function renderProduct(product) {
    currentProduct = product;
    document.title = `${product.name} - StockKeeper Inventory`;

    // textContent (not innerHTML) never interprets HTML, so no escaping is needed here.
    document.getElementById("productName").textContent = product.name;
    document.getElementById("productSku").textContent = product.sku;
    document.getElementById("productBadge").innerHTML = stockBadge(product);
    document.getElementById("editLink").href = `product-form.html?id=${product.id}`;

    document.getElementById("stockFigure").textContent = formatNumber(product.stockQuantity);
    document.getElementById("stockFigure").className =
        "stock-figure my-2 " + (product.stockQuantity === 0 ? "text-danger" : product.isLowStock ? "text-warning" : "");
    document.getElementById("thresholdText").textContent =
        `Minimum level: ${formatNumber(product.minimumStockThreshold)} units`;
    document.getElementById("availableStock").textContent = formatNumber(product.stockQuantity);

    document.getElementById("productDetails").innerHTML = `
        <div class="detail-label">Category</div>
        <div class="detail-value"><a href="products.html?categoryId=${product.categoryId}">${escapeHtml(product.categoryName)}</a></div>
        <div class="detail-label">Unit price</div>
        <div class="detail-value">${formatMoney(product.unitPrice)}</div>
        <div class="detail-label">Stock value</div>
        <div class="detail-value">${formatMoney(product.unitPrice * product.stockQuantity)}</div>
        <div class="detail-label">Description</div>
        <div class="detail-value pre-wrap">${product.description ? escapeHtml(product.description) : '<span class="text-secondary">No description</span>'}</div>
        <div class="detail-label">Created</div>
        <div class="detail-value">${formatDateTime(product.createdAt)}</div>
        <div class="detail-label">Last updated</div>
        <div class="detail-value mb-0">${formatDateTime(product.updatedAt)}</div>`;

    // Products with stock history cannot be deleted (the API would answer 409), so say why up front.
    const hasHistory = product.movementCount > 0;
    document.getElementById("deleteButton").disabled = hasHistory;
    document.getElementById("deleteHint").hidden = !hasHistory;
}

async function loadMovements() {
    const table = document.getElementById("movementsTable");
    table.innerHTML = loadingHtml("Loading history...");

    try {
        const result = await api.getStockMovements(productId, movementsPage, MOVEMENTS_PAGE_SIZE);
        table.innerHTML = renderMovements(result.items);
        renderPagination("movementsPagination", result, page => {
            movementsPage = page;
            loadMovements();
        });
    } catch (error) {
        table.innerHTML = "";
        showError("stockAlert", error);
    }
}

function renderMovements(movements) {
    if (movements.length === 0) {
        return emptyStateHtml("No stock movements yet. Use Stock in to receive goods.");
    }

    return `<div class="table-responsive">
        <table class="table table-sm table-hover mb-0">
            <thead>
                <tr>
                    <th>Date</th><th>Type</th><th class="text-end">Quantity</th>
                    <th class="text-end">Before</th><th class="text-end">After</th><th>Note</th>
                </tr>
            </thead>
            <tbody>
                ${movements.map(m => `
                    <tr>
                        <td class="small text-nowrap">${formatDateTime(m.createdAt)}</td>
                        <td>${movementTypeBadge(m.type)}</td>
                        <td class="text-end ${m.type === "StockIn" ? "qty-in" : "qty-out"}">${signedQuantity(m)}</td>
                        <td class="text-end text-secondary">${formatNumber(m.previousQuantity)}</td>
                        <td class="text-end fw-semibold">${formatNumber(m.newQuantity)}</td>
                        <td class="small">${escapeHtml(m.note)}</td>
                    </tr>`).join("")}
            </tbody>
        </table>
    </div>`;
}

// ---------- Stock in / stock out ----------

// Both forms work the same way, only the API call and the wording differ.
function setUpStockForm(formId, quantityId, noteId, buttonId, apiCall, successVerb) {
    const form = document.getElementById(formId);
    const button = document.getElementById(buttonId);

    form.addEventListener("submit", async event => {
        event.preventDefault();
        clearAlert("stockAlert");

        if (!validateForm(form)) {
            return;
        }

        const quantity = Number(document.getElementById(quantityId).value);
        const note = document.getElementById(noteId).value.trim();

        setButtonLoading(button, true, "Saving...");
        try {
            const result = await apiCall(productId, { quantity: quantity, note: note || null });

            renderProduct(result.product);
            form.reset();
            resetFormValidation(form);
            showAlert("stockAlert",
                `${successVerb} ${formatNumber(quantity)} unit(s). Stock went from ` +
                `${formatNumber(result.movement.previousQuantity)} to ${formatNumber(result.movement.newQuantity)}.`,
                "success");

            movementsPage = 1;
            await loadMovements();
        } catch (error) {
            // e.g. 409 "Insufficient stock for 'Keyboard': requested 50, but only 12 available."
            showError("stockAlert", error);
        } finally {
            setButtonLoading(button, false);
        }
    });
}

setUpStockForm("stockInForm", "stockInQuantity", "stockInNote", "stockInButton", api.stockIn, "Added");
setUpStockForm("stockOutForm", "stockOutQuantity", "stockOutNote", "stockOutButton", api.stockOut, "Removed");

// ---------- Delete ----------

document.getElementById("deleteButton").addEventListener("click", async () => {
    const confirmed = await confirmDialog(
        `Delete "${currentProduct.name}" (${currentProduct.sku})? This cannot be undone.`, "Delete product");
    if (!confirmed) {
        return;
    }

    const button = document.getElementById("deleteButton");
    setButtonLoading(button, true, "Deleting...");
    try {
        await api.deleteProduct(productId);
        setFlashMessage(`Product "${currentProduct.name}" was deleted.`);
        window.location.href = "products.html";
    } catch (error) {
        showError("alertContainer", error);
        setButtonLoading(button, false);
    }
});
