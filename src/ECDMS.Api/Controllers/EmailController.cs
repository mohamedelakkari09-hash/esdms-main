using ECDMS.Application.Reports;
using ECDMS.Api;
using ECDMS.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EmailController : ControllerBase
{
    private readonly IReportService _reports;
    private readonly EcdmsDbContext _db;

    public EmailController(IReportService reports, EcdmsDbContext db)
    {
        _reports = reports;
        _db = db;
    }

    [HttpPost("incoming")]
    public async Task<IActionResult> Incoming([FromBody] EmailIntakeRequest request, CancellationToken ct)
    {
        var description = string.IsNullOrWhiteSpace(request.Body)
            ? (request.Subject ?? string.Empty)
            : request.Body;

        if (description.Trim().Length < 10)
            return BadRequest("Email body/subject must be at least 10 characters.");

        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        var type = await _db.IncidentTypes.FirstOrDefaultAsync(t => t.Id == request.IncidentTypeId, ct);
        if (type is null)
            return BadRequest("Unknown incident type.");

        var result = await _reports.CreateAsync(actor, new CreateReportRequest(
            Channel: "Email",
            ReporterName: request.Sender,
            ReporterContact: request.Sender,
            IncidentTypeId: request.IncidentTypeId,
            Description: description,
            Address: request.Address,
            Lat: null,
            Lon: null), ct);

        return Ok(new
        {
            report = result.Report.Id,
            reference = result.Report.ReferenceNo,
            status = result.Report.VerificationStatus.ToString(),
            similar = result.SimilarReports.Count,
        });
    }
}

public sealed record EmailIntakeRequest(
    string Sender,
    string? Subject,
    string? Body,
    Guid IncidentTypeId,
    string? Address);