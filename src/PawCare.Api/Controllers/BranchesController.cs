using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawCare.Infrastructure.Data;

namespace PawCare.Api.Controllers;

[ApiController]
public sealed class BranchesController(MasterErpDbContext db) : ControllerBase
{
    [HttpGet("/health")]
    public IActionResult Health() => Ok(new { status = "ok" });

    [HttpGet("/api/branches")]
    public async Task<IActionResult> GetActiveBranches(CancellationToken cancellationToken)
    {
        try
        {
            var branches = await db.Companies
                .AsNoTracking()
                .Where(company => company.IsActive && db.CompanyDatabases.Any(database =>
                    database.CompanyId == company.CompanyId && database.IsActive))
                .OrderBy(company => company.CompanyCode)
                .Select(company => new { Code = company.CompanyCode, Name = company.CompanyName })
                .ToListAsync(cancellationToken);

            return Ok(branches);
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
