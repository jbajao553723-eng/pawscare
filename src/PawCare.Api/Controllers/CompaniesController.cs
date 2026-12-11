using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawCare.Domain.Entities;
using PawCare.Infrastructure.Data;

namespace PawCare.Api.Controllers;

[ApiController]
public sealed class CompaniesController(MasterErpDbContext db, IHostEnvironment environment) : ControllerBase
{
    private IActionResult? RequireDevelopment() =>
        environment.IsDevelopment() ? null : NotFound();

    // ---- Companies CRUD ----

    [HttpGet("/companies")]
    public async Task<IActionResult> GetCompanies(CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        var companies = await db.Companies.AsNoTracking().OrderBy(x => x.CompanyId).ToListAsync(cancellationToken);
        return Ok(companies);
    }

    [HttpGet("/companies/{companyId:int}")]
    public async Task<IActionResult> GetCompany(int companyId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(x => x.CompanyId == companyId, cancellationToken);
        return company is null ? NotFound($"Company {companyId} not found.") : Ok(company);
    }

    [HttpPost("/companies")]
    public async Task<IActionResult> CreateCompany([FromBody] Company company, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(company.CompanyCode) || string.IsNullOrWhiteSpace(company.CompanyName))
            return BadRequest("Company code and name are required.");

        company.CompanyCode = company.CompanyCode.Trim();
        company.CompanyName = company.CompanyName.Trim();
        try
        {
            db.Companies.Add(company);
            await db.SaveChangesAsync(cancellationToken);
            return Created($"/companies/{company.CompanyId}", company);
        }
        catch (DbUpdateException ex)
        {
            return Conflict(new { error = "Could not create company. Verify the company code is unique.", detail = ex.InnerException?.Message ?? ex.Message });
        }
    }

    [HttpPut("/companies/{companyId:int}")]
    public async Task<IActionResult> UpdateCompany(int companyId, [FromBody] Company updated, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(updated.CompanyCode) || string.IsNullOrWhiteSpace(updated.CompanyName))
            return BadRequest("Company code and name are required.");

        var existing = await db.Companies.FirstOrDefaultAsync(x => x.CompanyId == companyId, cancellationToken);
        if (existing is null) return NotFound($"Company {companyId} not found.");

        existing.CompanyCode = updated.CompanyCode.Trim();
        existing.CompanyName = updated.CompanyName.Trim();
        existing.IsActive = updated.IsActive;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Ok(existing);
        }
        catch (DbUpdateException ex)
        {
            return Conflict(new { error = "Could not update company.", detail = ex.InnerException?.Message ?? ex.Message });
        }
    }

    [HttpDelete("/companies/{companyId:int}")]
    public async Task<IActionResult> DeleteCompany(int companyId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        var existing = await db.Companies.FirstOrDefaultAsync(x => x.CompanyId == companyId, cancellationToken);
        if (existing is null) return NotFound($"Company {companyId} not found.");

        var hasDependencies = await db.CompanyDatabases.AnyAsync(x => x.CompanyId == companyId, cancellationToken)
            || await db.Devices.AnyAsync(x => x.CompanyId == companyId, cancellationToken);
        if (hasDependencies)
        {
            existing.IsActive = false;
            await db.SaveChangesAsync(cancellationToken);
            return Ok(new { existing.CompanyId, existing.IsActive, message = "Company deactivated because dependent devices or database registrations exist." });
        }

        db.Companies.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ---- Devices CRUD ----

    [HttpGet("/devices")]
    public async Task<IActionResult> GetDevices(CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        return Ok(await db.Devices.AsNoTracking().OrderBy(x => x.DeviceId).ToListAsync(cancellationToken));
    }

    [HttpPost("/devices")]
    public async Task<IActionResult> CreateDevice([FromBody] Device device, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(device.DeviceCode) || string.IsNullOrWhiteSpace(device.DeviceName))
            return BadRequest("Device code and name are required.");
        if (!await db.Companies.AnyAsync(x => x.CompanyId == device.CompanyId, cancellationToken))
            return BadRequest("Company does not exist.");

        device.DeviceCode = device.DeviceCode.Trim();
        device.DeviceName = device.DeviceName.Trim();
        try
        {
            db.Devices.Add(device);
            await db.SaveChangesAsync(cancellationToken);
            return Created($"/devices/{device.DeviceId}", device);
        }
        catch (DbUpdateException ex)
        {
            return Conflict(new { error = "Could not create device.", detail = ex.InnerException?.Message ?? ex.Message });
        }
    }

    [HttpPut("/devices/{deviceId:int}")]
    public async Task<IActionResult> UpdateDevice(int deviceId, [FromBody] Device updated, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(updated.DeviceCode) || string.IsNullOrWhiteSpace(updated.DeviceName))
            return BadRequest("Device code and name are required.");

        var existing = await db.Devices.FirstOrDefaultAsync(x => x.DeviceId == deviceId, cancellationToken);
        if (existing is null) return NotFound($"Device {deviceId} not found.");

        existing.DeviceCode = updated.DeviceCode.Trim();
        existing.DeviceName = updated.DeviceName.Trim();
        existing.IsActive = updated.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    [HttpDelete("/devices/{deviceId:int}")]
    public async Task<IActionResult> DeleteDevice(int deviceId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        var existing = await db.Devices.FirstOrDefaultAsync(x => x.DeviceId == deviceId, cancellationToken);
        if (existing is null) return NotFound($"Device {deviceId} not found.");

        db.Devices.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ---- Company Databases CRUD ----

    [HttpGet("/company-databases")]
    public async Task<IActionResult> GetCompanyDatabases(CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        return Ok(await db.CompanyDatabases.AsNoTracking().OrderBy(x => x.CompanyDatabaseId).ToListAsync(cancellationToken));
    }

    [HttpPost("/company-databases")]
    public async Task<IActionResult> CreateCompanyDatabase([FromBody] CompanyDatabase registration, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (!await db.Companies.AnyAsync(x => x.CompanyId == registration.CompanyId, cancellationToken))
            return BadRequest("Company does not exist.");
        if (string.IsNullOrWhiteSpace(registration.ServerName) || string.IsNullOrWhiteSpace(registration.DatabaseName))
            return BadRequest("Server name and database name are required.");
        if (string.IsNullOrWhiteSpace(registration.CredentialKey))
            return BadRequest("Credential key is required.");

        try
        {
            db.CompanyDatabases.Add(registration);
            await db.SaveChangesAsync(cancellationToken);
            return Created($"/company-databases/{registration.CompanyDatabaseId}", registration);
        }
        catch (DbUpdateException ex)
        {
            return Conflict(new { error = "Could not register company database.", detail = ex.InnerException?.Message ?? ex.Message });
        }
    }

    [HttpPut("/company-databases/{companyDatabaseId:int}")]
    public async Task<IActionResult> UpdateCompanyDatabase(int companyDatabaseId, [FromBody] CompanyDatabase updated, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(updated.ServerName) || string.IsNullOrWhiteSpace(updated.DatabaseName) || string.IsNullOrWhiteSpace(updated.CredentialKey))
            return BadRequest("Server name, database name, and credential key are required.");

        var existing = await db.CompanyDatabases.FirstOrDefaultAsync(x => x.CompanyDatabaseId == companyDatabaseId, cancellationToken);
        if (existing is null) return NotFound($"Company database registration {companyDatabaseId} not found.");

        existing.ServerName = updated.ServerName.Trim();
        existing.DatabaseName = updated.DatabaseName.Trim();
        existing.CredentialKey = updated.CredentialKey.Trim();
        existing.IsActive = updated.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    [HttpDelete("/company-databases/{companyDatabaseId:int}")]
    public async Task<IActionResult> DeleteCompanyDatabase(int companyDatabaseId, CancellationToken cancellationToken)
    {
        if (RequireDevelopment() is { } blocked) return blocked;
        var existing = await db.CompanyDatabases.FirstOrDefaultAsync(x => x.CompanyDatabaseId == companyDatabaseId, cancellationToken);
        if (existing is null) return NotFound($"Company database registration {companyDatabaseId} not found.");

        db.CompanyDatabases.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
