using ECDMS.Application.Reports;
using ECDMS.Api;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SmsController : ControllerBase
{
    private readonly IReportService _reports;
    private readonly EcdmsDbContext _db;

    public SmsController(IReportService reports, EcdmsDbContext db)
    {
        _reports = reports;
        _db = db;
    }

    [HttpPost("incoming")]
    public async Task<IActionResult> Incoming([FromBody] SmsIntakeRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Trim().Length < 10)
            return BadRequest("Message must be at least 10 characters.");

        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        var type = await _db.IncidentTypes.FirstOrDefaultAsync(t => t.Id == request.IncidentTypeId, ct);
        if (type is null)
            return BadRequest("Unknown incident type.");

        var result = await _reports.CreateAsync(actor, new CreateReportRequest(
            Channel: "SMS",
            ReporterName: request.SenderPhone,
            ReporterContact: request.SenderPhone,
            IncidentTypeId: request.IncidentTypeId,
            Description: request.Message,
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

public sealed record SmsIntakeRequest(
    string SenderPhone,
    string Message,
    Guid IncidentTypeId,
    string? Address);