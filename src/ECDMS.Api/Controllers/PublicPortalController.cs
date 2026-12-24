using System.ComponentModel.DataAnnotations;
using ECDMS.Application.Identity;
using ECDMS.Application.Reports;
using ECDMS.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Api.Controllers;

[ApiController]
[Route("api/public")]
[EnableRateLimiting("public-portal")]
public sealed class PublicPortalController : ControllerBase
{
    private readonly EcdmsDbContext _db;
    private readonly IReportService _reports;
    private readonly ApiActors _actors;
    private readonly IPermissionService _permissions;

    public PublicPortalController(
        EcdmsDbContext db,
        IReportService reports,
        ApiActors actors,
        IPermissionService permissions)
    {
        _db = db;
        _reports = reports;
        _actors = actors;
        _permissions = permissions;
    }

    [HttpGet("incident-types")]
    public async Task<IActionResult> GetIncidentTypes(CancellationToken cancellationToken)
    {
        var types = await _db.IncidentTypes
            .AsNoTracking()
            .Where(type => type.IsActive && !type.IsArchived)
            .OrderBy(type => type.Sort)
            .ThenBy(type => type.NameAr)
            .Select(type => new { type.Id, type.NameAr })
            .ToListAsync(cancellationToken);

        return Ok(types);
    }

    [HttpPost("reports")]
    [RequestSizeLimit(32 * 1024)]
    public async Task<IActionResult> Submit(
        [FromBody] PublicReportRequest request,
        CancellationToken cancellationToken)
    {
        var actorIsAvailable = await _db.Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == _actors.PublicIntakeActorId
                && user.IsActive && !user.IsArchived && !user.IsDemo,
                cancellationToken);
        if (!actorIsAvailable)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "Public report intake is not configured with an active service user.");
        }

        var permissions = await _permissions.GetPermissionsAsync(_actors.PublicIntakeActorId, cancellationToken);
        if (permissions.Count != 1 || permissions[0] != "report.create")
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The configured public intake user must have exactly the report.create permission.");
        }

        if (!await _db.IncidentTypes
            .AnyAsync(type => type.Id == request.IncidentTypeId && type.IsActive && !type.IsArchived,
                cancellationToken))
        {
            return BadRequest("Unknown or inactive incident type.");
        }

        var description = string.IsNullOrWhiteSpace(request.Description)
            ? request.Title
            : request.Description;

        var result = await _reports.CreateAsync(_actors.PublicIntakeActorId, new CreateReportRequest(
            Channel: "External",
            ReporterName: request.ReporterName,
            ReporterContact: request.ReporterContact,
            IncidentTypeId: request.IncidentTypeId,
            Description: description,
            Address: request.Address,
            Lat: request.Lat,
            Lon: request.Lon), cancellationToken);

        return Ok(new
        {
            reference = result.Report.ReferenceNo,
            status = result.Report.VerificationStatus.ToString(),
        });
    }
}

public sealed record PublicReportRequest(
    [property: Required, StringLength(200, MinimumLength = 10)] string Title,
    [property: StringLength(4000)] string? Description,
    [property: Required] Guid IncidentTypeId,
    [property: StringLength(120)] string? ReporterName,
    [property: StringLength(120)] string? ReporterContact,
    [property: StringLength(500)] string? Address,
    [property: Range(typeof(decimal), "-90", "90")] decimal? Lat,
    [property: Range(typeof(decimal), "-180", "180")] decimal? Lon);
