// categories.js - categories.html
// List, add, edit and delete categories (GET/POST/PUT/DELETE /api/categories).

renderNavbar("categories");

const form = document.getElementById("categoryForm");
const nameInput = document.getElementById("categoryName");
const descriptionInput = document.getElementById("categoryDescription");
const saveButton = document.getElementById("saveButton");
const cancelEditButton = document.getElementById("cancelEditButton");

let categories = [];
let editingCategoryId = null; // null = the form adds a new category

loadCategories();

async function loadCategories() {
    const table = document.getElementById("categoriesTable");
    table.innerHTML = loadingHtml("Loading categories...");

    try {
        categories = await api.getCategories();
        table.innerHTML = renderTable();

        table.querySelectorAll("[data-edit]").forEach(button =>
            button.addEventListener("click", () => startEdit(Number(button.dataset.edit))));
        table.querySelectorAll("[data-delete]").forEach(button =>
            button.addEventListener("click", () => deleteCategory(Number(button.dataset.delete), button)));
    } catch (error) {
        table.innerHTML = "";
        showError("alertContainer", error);
    }
}

function renderTable() {
    if (categories.length === 0) {
        return emptyStateHtml("No categories yet. Add your first one with the form.");
    }

    return `<div class="table-responsive">
        <table class="table table-hover mb-0">
            <thead><tr><th>Name</th><th>Description</th><th class="text-end">Products</th><th class="text-end">Actions</th></tr></thead>
            <tbody>
                ${categories.map(c => `
                    <tr>
                        <td class="fw-semibold">${escapeHtml(c.name)}</td>
                        <td class="small text-secondary">${escapeHtml(c.description)}</td>
                        <td class="text-end"><a href="products.html?categoryId=${c.id}">${formatNumber(c.productCount)}</a></td>
                        <td class="text-end text-nowrap">
                            <button type="button" class="btn btn-sm btn-outline-primary" data-edit="${c.id}">Edit</button>
                            <button type="button" class="btn btn-sm btn-outline-danger" data-delete="${c.id}">Delete</button>
                        </td>
                    </tr>`).join("")}
            </tbody>
        </table>
    </div>`;
}

function startEdit(id) {
    const category = categories.find(c => c.id === id);
    editingCategoryId = id;
    nameInput.value = category.name;
    descriptionInput.value = category.description || "";
    document.getElementById("formTitle").textContent = `Edit category "${category.name}"`;
    saveButton.textContent = "Save changes";
    cancelEditButton.hidden = false;
    nameInput.focus();
}

function stopEdit() {
    editingCategoryId = null;
    form.reset();
    resetFormValidation(form);
    document.getElementById("formTitle").textContent = "Add category";
    saveButton.textContent = "Add category";
    cancelEditButton.hidden = true;
}

cancelEditButton.addEventListener("click", stopEdit);

form.addEventListener("submit", async event => {
    event.preventDefault();
    clearAlert("alertContainer");

    if (!validateForm(form)) {
        return;
    }

    const request = {
        name: nameInput.value.trim(),
        description: descriptionInput.value.trim() || null
    };

    setButtonLoading(saveButton, true);
    try {
        if (editingCategoryId === null) {
            await api.createCategory(request);
            showAlert("alertContainer", `Category "${request.name}" added.`, "success");
        } else {
            await api.updateCategory(editingCategoryId, request);
            showAlert("alertContainer", `Category "${request.name}" updated.`, "success");
        }
        setButtonLoading(saveButton, false);
        stopEdit();
        await loadCategories();
    } catch (error) {
        // e.g. 409 "A category named 'Electronics' already exists."
        setButtonLoading(saveButton, false);
        showError("alertContainer", error);
    }
});

async function deleteCategory(id, button) {
    const category = categories.find(c => c.id === id);
    const confirmed = await confirmDialog(`Delete the category "${category.name}"?`, "Delete category");
    if (!confirmed) {
        return;
    }

    clearAlert("alertContainer");
    setButtonLoading(button, true, "Deleting...");
    try {
        await api.deleteCategory(id);
        if (editingCategoryId === id) {
            stopEdit();
        }
        showAlert("alertContainer", `Category "${category.name}" deleted.`, "success");
        await loadCategories();
    } catch (error) {
        // 409 when the category still has products - the API explains what to do.
        setButtonLoading(button, false);
        showError("alertContainer", error);
    }
}
