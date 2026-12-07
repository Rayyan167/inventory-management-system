using Inventory.Api.DTOs;
using Inventory.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Controllers;

/// <summary>
/// Product endpoints, including the stock endpoints (stock-in, stock-out, movement history),
/// because stock always belongs to one product: /api/products/{id}/stock-in.
/// </summary>
[ApiController]
[Route("api/products")]
[Produces("application/json")]
public class ProductsController : ControllerBase
{
    private readonly ProductService _productService;
    private readonly StockService _stockService;

    public ProductsController(ProductService productService, StockService stockService)
    {
        _productService = productService;
        _stockService = stockService;
    }

    // ---------- Products ----------

    /// <summary>
    /// Lists products with search (name or SKU), category filter, low-stock filter, sorting and paging.
    /// Example: GET /api/products?search=key&amp;categoryId=1&amp;sortBy=price&amp;sortDirection=desc&amp;page=1&amp;pageSize=10
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<ProductDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ProductDto>>> GetAll([FromQuery] ProductQueryParameters parameters)
    {
        return Ok(await _productService.GetProductsAsync(parameters));
    }

    /// <summary>Lists every product whose stock is at or below its minimum threshold (lowest stock first).</summary>
    [HttpGet("low-stock")]
    [ProducesResponseType(typeof(List<ProductDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<ProductDto>>> GetLowStock()
    {
        return Ok(await _productService.GetLowStockAsync());
    }

    /// <summary>Gets one product.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDto>> GetById(int id)
    {
        return Ok(await _productService.GetByIdAsync(id));
    }

    /// <summary>
    /// Creates a product. A non-zero stockQuantity is recorded as an opening StockIn movement.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> Create(CreateProductRequest request)
    {
        ProductDto created = await _productService.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>
    /// Edits a product's details. Does NOT change the stock quantity - use stock-in / stock-out for that.
    /// </summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> Update(int id, UpdateProductRequest request)
    {
        return Ok(await _productService.UpdateAsync(id, request));
    }

    /// <summary>Deletes a product. Returns 409 if the product has stock movement history.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id)
    {
        await _productService.DeleteAsync(id);
        return NoContent();
    }

    // ---------- Stock ----------

    /// <summary>Adds stock (e.g. a supplier delivery) and records a StockIn movement.</summary>
    [HttpPost("{id:int}/stock-in")]
    [ProducesResponseType(typeof(StockChangeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StockChangeResultDto>> StockIn(int id, StockChangeRequest request)
    {
        return Ok(await _stockService.StockInAsync(id, request));
    }

    /// <summary>
    /// Removes stock (e.g. a sale) and records a StockOut movement.
    /// Returns 409 Conflict if there is not enough stock - stock can never become negative.
    /// </summary>
    [HttpPost("{id:int}/stock-out")]
    [ProducesResponseType(typeof(StockChangeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StockChangeResultDto>> StockOut(int id, StockChangeRequest request)
    {
        return Ok(await _stockService.StockOutAsync(id, request));
    }

    /// <summary>A product's stock movement history, newest first, paginated.</summary>
    [HttpGet("{id:int}/stock-movements")]
    [ProducesResponseType(typeof(PagedResult<StockMovementDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<StockMovementDto>>> GetStockMovements(
        int id, [FromQuery] StockMovementQueryParameters parameters)
    {
        return Ok(await _stockService.GetMovementsAsync(id, parameters));
    }
}
