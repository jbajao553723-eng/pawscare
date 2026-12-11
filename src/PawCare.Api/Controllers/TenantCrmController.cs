using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawCare.Domain.Entities;
using PawCare.Infrastructure.Services;

namespace PawCare.Api.Controllers;

[ApiController]
public sealed class TenantCrmController(ITenantDbContextFactory factory, IHostEnvironment environment) : ControllerBase
{
    private IActionResult? RequireDevelopment() =>
        environment.IsDevelopment() ? null : NotFound();

    [HttpGet("/test-tenant/{companyId:int}")]
    public async Task<IActionResult> TestTenant(int companyId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        try
        {
            await using var tenant = await factory.CreateAsync(companyId, cancellationToken);
            var productCount = await tenant.Products.CountAsync(cancellationToken);
            return Ok(new { companyId, canConnect = true, productCount });
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(ex.Message);
        }
    }

    // ---- Products CRUD ----

    [HttpGet("/tenant/{companyId:int}/products")]
    public async Task<IActionResult> GetProducts(int companyId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        return Ok(await db.Products.AsNoTracking().OrderBy(x => x.ProductId).ToListAsync(cancellationToken));
    }

    [HttpGet("/tenant/{companyId:int}/products/{productId:int}")]
    public async Task<IActionResult> GetProduct(int companyId, int productId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == productId, cancellationToken);
        return product is null ? NotFound($"Product {productId} not found.") : Ok(product);
    }

    [HttpPost("/tenant/{companyId:int}/products")]
    public async Task<IActionResult> CreateProduct(int companyId, [FromBody] Product product, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(product.ProductCode) || string.IsNullOrWhiteSpace(product.ProductName))
            return BadRequest("Product code and name are required.");
        if (product.UnitPrice < 0)
            return BadRequest("Unit price cannot be negative.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        product.ProductCode = product.ProductCode.Trim();
        product.ProductName = product.ProductName.Trim();
        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        return Created($"/tenant/{companyId}/products/{product.ProductId}", product);
    }

    [HttpPut("/tenant/{companyId:int}/products/{productId:int}")]
    public async Task<IActionResult> UpdateProduct(int companyId, int productId, [FromBody] Product updated, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(updated.ProductCode) || string.IsNullOrWhiteSpace(updated.ProductName))
            return BadRequest("Product code and name are required.");
        if (updated.UnitPrice < 0)
            return BadRequest("Unit price cannot be negative.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Products.FirstOrDefaultAsync(x => x.ProductId == productId, cancellationToken);
        if (existing is null) return NotFound($"Product {productId} not found.");

        existing.ProductCode = updated.ProductCode.Trim();
        existing.ProductName = updated.ProductName.Trim();
        existing.UnitPrice = updated.UnitPrice;
        existing.IsActive = updated.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    [HttpDelete("/tenant/{companyId:int}/products/{productId:int}")]
    public async Task<IActionResult> DeleteProduct(int companyId, int productId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Products.FirstOrDefaultAsync(x => x.ProductId == productId, cancellationToken);
        if (existing is null) return NotFound($"Product {productId} not found.");

        db.Products.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ---- Customers CRUD ----

    [HttpGet("/tenant/{companyId:int}/customers")]
    public async Task<IActionResult> GetCustomers(int companyId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        return Ok(await db.Customers.AsNoTracking().OrderBy(x => x.CustomerId).ToListAsync(cancellationToken));
    }

    [HttpGet("/tenant/{companyId:int}/customers/{customerId:int}")]
    public async Task<IActionResult> GetCustomer(int companyId, int customerId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken);
        return customer is null ? NotFound($"Customer {customerId} not found.") : Ok(customer);
    }

    [HttpPost("/tenant/{companyId:int}/customers")]
    public async Task<IActionResult> CreateCustomer(int companyId, [FromBody] Customer customer, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(customer.CustomerCode) || string.IsNullOrWhiteSpace(customer.CustomerName))
            return BadRequest("Customer code and name are required.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        customer.CustomerCode = customer.CustomerCode.Trim();
        customer.CustomerName = customer.CustomerName.Trim();
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        return Created($"/tenant/{companyId}/customers/{customer.CustomerId}", customer);
    }

    [HttpPut("/tenant/{companyId:int}/customers/{customerId:int}")]
    public async Task<IActionResult> UpdateCustomer(int companyId, int customerId, [FromBody] Customer updated, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(updated.CustomerCode) || string.IsNullOrWhiteSpace(updated.CustomerName))
            return BadRequest("Customer code and name are required.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Customers.FirstOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken);
        if (existing is null) return NotFound($"Customer {customerId} not found.");

        existing.CustomerCode = updated.CustomerCode.Trim();
        existing.CustomerName = updated.CustomerName.Trim();
        existing.ContactNumber = updated.ContactNumber;
        existing.EmailAddress = updated.EmailAddress;
        existing.Address = updated.Address;
        existing.IsActive = updated.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    [HttpDelete("/tenant/{companyId:int}/customers/{customerId:int}")]
    public async Task<IActionResult> DeleteCustomer(int companyId, int customerId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Customers.FirstOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken);
        if (existing is null) return NotFound($"Customer {customerId} not found.");

        db.Customers.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ---- Suppliers CRUD ----

    [HttpGet("/tenant/{companyId:int}/suppliers")]
    public async Task<IActionResult> GetSuppliers(int companyId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        return Ok(await db.Suppliers.AsNoTracking().OrderBy(x => x.SupplierId).ToListAsync(cancellationToken));
    }

    [HttpGet("/tenant/{companyId:int}/suppliers/{supplierId:int}")]
    public async Task<IActionResult> GetSupplier(int companyId, int supplierId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.SupplierId == supplierId, cancellationToken);
        return supplier is null ? NotFound($"Supplier {supplierId} not found.") : Ok(supplier);
    }

    [HttpPost("/tenant/{companyId:int}/suppliers")]
    public async Task<IActionResult> CreateSupplier(int companyId, [FromBody] Supplier supplier, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(supplier.SupplierCode) || string.IsNullOrWhiteSpace(supplier.SupplierName))
            return BadRequest("Supplier code and name are required.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        supplier.SupplierCode = supplier.SupplierCode.Trim();
        supplier.SupplierName = supplier.SupplierName.Trim();
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(cancellationToken);
        return Created($"/tenant/{companyId}/suppliers/{supplier.SupplierId}", supplier);
    }

    [HttpPut("/tenant/{companyId:int}/suppliers/{supplierId:int}")]
    public async Task<IActionResult> UpdateSupplier(int companyId, int supplierId, [FromBody] Supplier updated, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(updated.SupplierCode) || string.IsNullOrWhiteSpace(updated.SupplierName))
            return BadRequest("Supplier code and name are required.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Suppliers.FirstOrDefaultAsync(x => x.SupplierId == supplierId, cancellationToken);
        if (existing is null) return NotFound($"Supplier {supplierId} not found.");

        existing.SupplierCode = updated.SupplierCode.Trim();
        existing.SupplierName = updated.SupplierName.Trim();
        existing.ContactPerson = updated.ContactPerson;
        existing.ContactNumber = updated.ContactNumber;
        existing.EmailAddress = updated.EmailAddress;
        existing.Address = updated.Address;
        existing.IsActive = updated.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    [HttpDelete("/tenant/{companyId:int}/suppliers/{supplierId:int}")]
    public async Task<IActionResult> DeleteSupplier(int companyId, int supplierId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Suppliers.FirstOrDefaultAsync(x => x.SupplierId == supplierId, cancellationToken);
        if (existing is null) return NotFound($"Supplier {supplierId} not found.");

        db.Suppliers.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ---- Inventories CRUD ----

    [HttpGet("/tenant/{companyId:int}/inventories")]
    public async Task<IActionResult> GetInventories(int companyId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        return Ok(await db.Inventories.AsNoTracking().OrderBy(x => x.InventoryId).ToListAsync(cancellationToken));
    }

    [HttpGet("/tenant/{companyId:int}/inventories/{inventoryId:int}")]
    public async Task<IActionResult> GetInventory(int companyId, int inventoryId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var inventory = await db.Inventories.AsNoTracking().FirstOrDefaultAsync(x => x.InventoryId == inventoryId, cancellationToken);
        return inventory is null ? NotFound($"Inventory {inventoryId} not found.") : Ok(inventory);
    }

    [HttpPost("/tenant/{companyId:int}/inventories")]
    public async Task<IActionResult> CreateInventory(int companyId, [FromBody] Inventory inventory, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (inventory.QuantityOnHand < 0 || inventory.ReorderLevel < 0)
            return BadRequest("Quantity and reorder level cannot be negative.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        if (!await db.Products.AnyAsync(x => x.ProductId == inventory.ProductId, cancellationToken))
            return BadRequest("Product does not exist in this tenant.");

        inventory.LastUpdatedAt = DateTime.UtcNow;
        db.Inventories.Add(inventory);
        await db.SaveChangesAsync(cancellationToken);
        return Created($"/tenant/{companyId}/inventories/{inventory.InventoryId}", inventory);
    }

    [HttpPut("/tenant/{companyId:int}/inventories/{inventoryId:int}")]
    public async Task<IActionResult> UpdateInventory(int companyId, int inventoryId, [FromBody] Inventory updated, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (updated.QuantityOnHand < 0 || updated.ReorderLevel < 0)
            return BadRequest("Quantity and reorder level cannot be negative.");

        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Inventories.FirstOrDefaultAsync(x => x.InventoryId == inventoryId, cancellationToken);
        if (existing is null) return NotFound($"Inventory {inventoryId} not found.");

        existing.QuantityOnHand = updated.QuantityOnHand;
        existing.ReorderLevel = updated.ReorderLevel;
        existing.LastUpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    [HttpDelete("/tenant/{companyId:int}/inventories/{inventoryId:int}")]
    public async Task<IActionResult> DeleteInventory(int companyId, int inventoryId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        await using var db = await factory.CreateAsync(companyId, cancellationToken);
        var existing = await db.Inventories.FirstOrDefaultAsync(x => x.InventoryId == inventoryId, cancellationToken);
        if (existing is null) return NotFound($"Inventory {inventoryId} not found.");

        db.Inventories.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
