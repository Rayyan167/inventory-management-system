// layout.js
// Shared helpers for every page: navigation bar, HTML escaping, formatting, alerts, loading states,
// delete confirmations and pagination controls.

// ---------- Navigation ----------

// Builds the top navigation bar once here instead of copying the same HTML into every page.
// On small screens Bootstrap collapses the links behind a "hamburger" button.
function renderNavbar(activePage) {
    const links = [
        { page: "dashboard", href: "index.html", text: "Dashboard" },
        { page: "products", href: "products.html", text: "Products" },
        { page: "new-product", href: "product-form.html", text: "Add Product" },
        { page: "categories", href: "categories.html", text: "Categories" },
        { page: "low-stock", href: "low-stock.html", text: "Low Stock" }
    ];

    const linksHtml = links.map(link => `
        <li class="nav-item">
            <a class="nav-link ${link.page === activePage ? "active" : ""}"
               ${link.page === activePage ? 'aria-current="page"' : ""}
               href="${link.href}">${link.text}</a>
        </li>`).join("");

    document.getElementById("navbar").innerHTML = `
        <nav class="navbar navbar-expand-md navbar-dark app-navbar">
            <div class="container-xl">
                <a class="navbar-brand fw-bold" href="index.html">Stock<span class="brand-accent">Keeper</span></a>
                <button class="navbar-toggler" type="button" data-bs-toggle="collapse" data-bs-target="#mainNav"
                        aria-controls="mainNav" aria-expanded="false" aria-label="Toggle navigation">
                    <span class="navbar-toggler-icon"></span>
                </button>
                <div class="collapse navbar-collapse" id="mainNav">
                    <ul class="navbar-nav ms-auto">${linksHtml}</ul>
                </div>
            </div>
        </nav>`;
}

// ---------- Escaping and formatting ----------

// IMPORTANT: always escape text that came from a user before putting it into innerHTML.
// Otherwise a product called "<img src=x onerror=alert(1)>" would run as code (XSS attack).
function escapeHtml(value) {
    if (value === null || value === undefined) {
        return "";
    }
    return String(value)
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll('"', "&quot;")
        .replaceAll("'", "&#39;");
}

const currencyFormatter = new Intl.NumberFormat(undefined, { style: "currency", currency: "USD" });
const numberFormatter = new Intl.NumberFormat();

function formatMoney(amount) {
    return currencyFormatter.format(amount);
}

function formatNumber(value) {
    return numberFormatter.format(value);
}

// The API sends UTC times like "2026-12-05T10:15:00Z"; show them in the user's local time.
function formatDateTime(isoString) {
    if (!isoString) {
        return "";
    }
    return new Date(isoString).toLocaleString(undefined, {
        year: "numeric", month: "short", day: "numeric", hour: "2-digit", minute: "2-digit"
    });
}

// Reads a whole-number id from the query string (?id=5). Returns null if missing or invalid.
function getIdFromQueryString() {
    const value = new URLSearchParams(window.location.search).get("id");
    const id = Number(value);
    return Number.isInteger(id) && id > 0 ? id : null;
}

// ---------- Badges ----------

function stockBadge(product) {
    if (product.stockQuantity === 0) {
        return '<span class="badge text-bg-danger">Out of stock</span>';
    }
    if (product.isLowStock) {
        return '<span class="badge text-bg-warning">Low stock</span>';
    }
    return '<span class="badge text-bg-success">In stock</span>';
}

function movementTypeBadge(type) {
    return type === "StockIn"
        ? '<span class="badge movement-in">Stock in</span>'
        : '<span class="badge movement-out">Stock out</span>';
}

// "+15" for stock in, "-3" for stock out.
function signedQuantity(movement) {
    return movement.type === "StockIn" ? `+${movement.quantity}` : `-${movement.quantity}`;
}

// ---------- Alerts and loading states ----------

// Shows a Bootstrap alert inside the element with the given id. "messages" can be a string or an array.
function showAlert(containerId, messages, type = "danger") {
    const list = Array.isArray(messages) ? messages : [messages];
    const body = list.length === 1
        ? escapeHtml(list[0])
        : `<ul class="mb-0">${list.map(m => `<li>${escapeHtml(m)}</li>`).join("")}</ul>`;

    document.getElementById(containerId).innerHTML = `
        <div class="alert alert-${type} alert-dismissible fade show" role="alert">
            ${body}
            <button type="button" class="btn-close" data-bs-dismiss="alert" aria-label="Close"></button>
        </div>`;
}

function clearAlert(containerId) {
    document.getElementById(containerId).innerHTML = "";
}

// Shows the error of a failed API call. ApiError has a list of messages; anything else is unexpected.
function showError(containerId, error) {
    showAlert(containerId, error instanceof ApiError ? error.messages : ["Something went wrong. Please try again."]);
}

// Shows a message on the NEXT page (e.g. "Product created" after redirecting to the details page).
function setFlashMessage(message) {
    sessionStorage.setItem("flashMessage", message);
}

function showFlashMessage(containerId) {
    const message = sessionStorage.getItem("flashMessage");
    if (message) {
        sessionStorage.removeItem("flashMessage");
        showAlert(containerId, message, "success");
    }
}

// Disables a button and shows a spinner while a request is running (prevents double submits).
function setButtonLoading(button, isLoading, loadingText = "Saving...") {
    if (isLoading) {
        button.dataset.originalText = button.innerHTML;
        button.disabled = true;
        button.innerHTML = `<span class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>${escapeHtml(loadingText)}`;
    } else {
        button.disabled = false;
        button.innerHTML = button.dataset.originalText || button.innerHTML;
    }
}

function loadingHtml(text = "Loading...") {
    return `<div class="text-center text-secondary py-4">
                <div class="spinner-border spinner-border-sm me-2" aria-hidden="true"></div>${escapeHtml(text)}
            </div>`;
}

function emptyStateHtml(text) {
    return `<div class="empty-state">${escapeHtml(text)}</div>`;
}

// ---------- Forms ----------

// Uses the browser's built-in validation (required, min, max, pattern) and Bootstrap's styles.
// Returns true when the form is valid. The server validates again - this is only for quick feedback.
function validateForm(form) {
    form.classList.add("was-validated");
    return form.checkValidity();
}

function resetFormValidation(form) {
    form.classList.remove("was-validated");
}

// ---------- Delete confirmation ----------

// Shows a Bootstrap modal and resolves to true (confirmed) or false (cancelled).
function confirmDialog(message, confirmButtonText = "Delete") {
    return new Promise(resolve => {
        const wrapper = document.createElement("div");
        wrapper.innerHTML = `
            <div class="modal fade" tabindex="-1" aria-labelledby="confirmTitle" aria-hidden="true">
              <div class="modal-dialog modal-dialog-centered">
                <div class="modal-content">
                  <div class="modal-header">
                    <h5 class="modal-title" id="confirmTitle">Please confirm</h5>
                    <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button>
                  </div>
                  <div class="modal-body">${escapeHtml(message)}</div>
                  <div class="modal-footer">
                    <button type="button" class="btn btn-outline-secondary" data-bs-dismiss="modal">Cancel</button>
                    <button type="button" class="btn btn-danger" data-confirm>${escapeHtml(confirmButtonText)}</button>
                  </div>
                </div>
              </div>
            </div>`;

        const modalElement = wrapper.firstElementChild;
        document.body.appendChild(modalElement);
        const modal = new bootstrap.Modal(modalElement);
        let confirmed = false;

        modalElement.querySelector("[data-confirm]").addEventListener("click", () => {
            confirmed = true;
            modal.hide();
        });

        // Runs after the modal has closed (by any button, the X or the Esc key).
        modalElement.addEventListener("hidden.bs.modal", () => {
            modalElement.remove();
            resolve(confirmed);
        });

        modal.show();
    });
}

// ---------- Pagination ----------

// Draws "Previous / Page X of Y / Next" for a PagedResult and calls onPageChange(newPage) on click.
function renderPagination(containerId, pagedResult, onPageChange) {
    const container = document.getElementById(containerId);

    if (pagedResult.totalPages <= 1) {
        container.innerHTML = pagedResult.totalCount > 0
            ? `<div class="text-secondary small">${formatNumber(pagedResult.totalCount)} result(s)</div>`
            : "";
        return;
    }

    container.innerHTML = `
        <div class="d-flex flex-wrap justify-content-between align-items-center gap-2">
            <div class="text-secondary small">
                Page ${pagedResult.page} of ${pagedResult.totalPages} &middot; ${formatNumber(pagedResult.totalCount)} result(s)
            </div>
            <div class="btn-group">
                <button type="button" class="btn btn-sm btn-outline-secondary" data-page="${pagedResult.page - 1}"
                        ${pagedResult.hasPreviousPage ? "" : "disabled"}>&laquo; Previous</button>
                <button type="button" class="btn btn-sm btn-outline-secondary" data-page="${pagedResult.page + 1}"
                        ${pagedResult.hasNextPage ? "" : "disabled"}>Next &raquo;</button>
            </div>
        </div>`;

    container.querySelectorAll("button[data-page]").forEach(button => {
        button.addEventListener("click", () => onPageChange(Number(button.dataset.page)));
    });
}

// Fills a <select> with categories. firstOptionText is e.g. "All categories" or "Choose a category...".
function fillCategorySelect(select, categories, firstOptionText, selectedId = "") {
    select.innerHTML = `<option value="">${escapeHtml(firstOptionText)}</option>` +
        categories.map(c => `<option value="${c.id}">${escapeHtml(c.name)}</option>`).join("");
    select.value = selectedId === null || selectedId === undefined ? "" : String(selectedId);
}
