// api.js
// The one place that talks to the ASP.NET Core API. Loaded on every page before the page's own script.

// A custom error type so pages can read the HTTP status and a list of readable messages.
class ApiError extends Error {
    constructor(status, messages) {
        super(messages.join(" "));
        this.status = status;      // e.g. 400, 404, 409 (0 = server not reachable)
        this.messages = messages;  // array of strings, one per validation error
    }
}

// Turns an error response (ProblemDetails / ValidationProblemDetails JSON) into readable messages.
//   Validation error (400): { "title": "...", "errors": { "UnitPrice": ["Unit price must be ..."] } }
//   Our own errors (404/409): { "title": "Conflict", "detail": "Insufficient stock for ..." }
async function readErrorMessages(response) {
    try {
        const problem = await response.json();
        const messages = [];

        if (problem.errors) {
            for (const field in problem.errors) {
                for (const message of problem.errors[field]) {
                    messages.push(message);
                }
            }
        }

        if (messages.length === 0 && problem.detail) {
            messages.push(problem.detail);
        }
        if (messages.length === 0 && problem.title) {
            messages.push(problem.title);
        }

        return messages.length > 0 ? messages : [`Request failed (${response.status}).`];
    } catch {
        // The body was empty or not JSON.
        return [`Request failed (${response.status}).`];
    }
}

/**
 * Sends a request to the API and returns the parsed JSON (or null for 204 No Content).
 * Throws ApiError for any non-2xx response.
 * @param {string} url     e.g. "/api/products?page=2"
 * @param {string} method  "GET", "POST", "PUT" or "DELETE"
 * @param {object} body    optional object, sent as JSON
 */
async function apiRequest(url, method = "GET", body = null) {
    const options = { method: method, headers: { "Accept": "application/json" } };

    if (body !== null) {
        options.headers["Content-Type"] = "application/json";
        options.body = JSON.stringify(body);
    }

    let response;
    try {
        response = await fetch(url, options);
    } catch {
        throw new ApiError(0, ["Cannot reach the server. Is the API running?"]);
    }

    if (!response.ok) {
        throw new ApiError(response.status, await readErrorMessages(response));
    }

    return response.status === 204 ? null : response.json();
}

// Small named wrappers so page scripts read like a list of API endpoints.
const api = {
    getDashboard: () => apiRequest("/api/dashboard"),

    getCategories: () => apiRequest("/api/categories"),
    createCategory: (category) => apiRequest("/api/categories", "POST", category),
    updateCategory: (id, category) => apiRequest(`/api/categories/${id}`, "PUT", category),
    deleteCategory: (id) => apiRequest(`/api/categories/${id}`, "DELETE"),

    // query = URLSearchParams with search, categoryId, lowStockOnly, sortBy, sortDirection, page, pageSize
    getProducts: (query) => apiRequest(`/api/products?${query.toString()}`),
    getLowStockProducts: () => apiRequest("/api/products/low-stock"),
    getProduct: (id) => apiRequest(`/api/products/${id}`),
    createProduct: (product) => apiRequest("/api/products", "POST", product),
    updateProduct: (id, product) => apiRequest(`/api/products/${id}`, "PUT", product),
    deleteProduct: (id) => apiRequest(`/api/products/${id}`, "DELETE"),

    stockIn: (id, change) => apiRequest(`/api/products/${id}/stock-in`, "POST", change),
    stockOut: (id, change) => apiRequest(`/api/products/${id}/stock-out`, "POST", change),
    getStockMovements: (id, page, pageSize) =>
        apiRequest(`/api/products/${id}/stock-movements?page=${page}&pageSize=${pageSize}`)
};
