// product-form.js - product-form.html
// Add product (POST /api/products) or, with ?id=5, edit product (PUT /api/products/5).

const productId = getIdFromQueryString(); // null = "add" mode
const isEditMode = productId !== null;

renderNavbar(isEditMode ? "products" : "new-product");

const form = document.getElementById("productForm");
const saveButton = document.getElementById("saveButton");
const categorySelect = document.getElementById("categoryId");

initialise();

async function initialise() {
    if (isEditMode) {
        document.title = "Edit product - StockKeeper Inventory";
        document.getElementById("formTitle").textContent = "Edit product";
        document.getElementById("formSubtitle").textContent = "Change the product's details";
        document.getElementById("backLink").href = `product-details.html?id=${productId}`;
        document.getElementById("backLink").textContent = "Back to product";
        document.getElementById("cancelLink").href = `product-details.html?id=${productId}`;
        // The opening-stock field only exists when creating. PUT never changes stock.
        document.getElementById("stockQuantityGroup").hidden = true;
        document.getElementById("stockLockedNote").hidden = false;
    }

    const formCard = document.getElementById("formCard");
    formCard.hidden = true;
    document.getElementById("formLoading").innerHTML = loadingHtml();

    try {
        // In edit mode load the categories and the product at the same time.
        const [categories, product] = await Promise.all([
            api.getCategories(),
            isEditMode ? api.getProduct(productId) : Promise.resolve(null)
        ]);

        fillCategorySelect(categorySelect, categories, "Choose a category...",
            product ? product.categoryId : new URLSearchParams(window.location.search).get("categoryId"));
        document.getElementById("noCategoriesHint").hidden = categories.length > 0;

        if (product) {
            fillForm(product);
        }
        formCard.hidden = false;
    } catch (error) {
        showError("alertContainer", error);
    } finally {
        document.getElementById("formLoading").innerHTML = "";
    }
}

function fillForm(product) {
    document.getElementById("name").value = product.name;
    document.getElementById("sku").value = product.sku;
    document.getElementById("description").value = product.description || "";
    document.getElementById("unitPrice").value = product.unitPrice;
    document.getElementById("minimumStockThreshold").value = product.minimumStockThreshold;
    document.getElementById("currentStock").textContent = `${formatNumber(product.stockQuantity)} units`;
}

// Reads the form into the JSON shape the API expects (CreateProductRequest / UpdateProductRequest).
function readForm() {
    const request = {
        name: document.getElementById("name").value.trim(),
        sku: document.getElementById("sku").value.trim(),
        description: document.getElementById("description").value.trim() || null,
        unitPrice: Number(document.getElementById("unitPrice").value),
        minimumStockThreshold: Number(document.getElementById("minimumStockThreshold").value || 0),
        categoryId: Number(categorySelect.value)
    };

    if (!isEditMode) {
        request.stockQuantity = Number(document.getElementById("stockQuantity").value || 0);
    }
    return request;
}

form.addEventListener("submit", async event => {
    event.preventDefault();
    clearAlert("alertContainer");

    if (!validateForm(form)) {
        showAlert("alertContainer", "Please fix the highlighted fields.");
        return;
    }

    setButtonLoading(saveButton, true);
    try {
        const saved = isEditMode
            ? await api.updateProduct(productId, readForm())
            : await api.createProduct(readForm());

        setFlashMessage(isEditMode ? "Product updated." : "Product created.");
        window.location.href = `product-details.html?id=${saved.id}`;
    } catch (error) {
        // e.g. 409 "A product with SKU 'KB-100' already exists." or 400 validation messages.
        showError("alertContainer", error);
        setButtonLoading(saveButton, false);
        window.scrollTo({ top: 0, behavior: "smooth" });
    }
});
