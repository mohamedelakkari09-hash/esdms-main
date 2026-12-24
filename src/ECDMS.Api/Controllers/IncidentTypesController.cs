using ECDMS.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class IncidentTypesController : ControllerBase
{
    private readonly EcdmsDbContext _db;
    public IncidentTypesController(EcdmsDbContext db) { _db = db; }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var types = await _db.IncidentTypes
            .Where(t => !t.IsArchived)
            .OrderBy(t => t.NameAr)
            .Select(t => new { t.Id, t.Code, t.NameAr, t.Category })
            .ToListAsync(ct);
        return Ok(types);
    }
}