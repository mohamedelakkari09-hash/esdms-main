using ECDMS.Application.Reports;
using ECDMS.Api;
using ECDMS.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class IotController : ControllerBase
{
    private readonly IReportService _reports;
    private readonly EcdmsDbContext _db;

    public IotController(IReportService reports, EcdmsDbContext db)
    {
        _reports = reports;
        _db = db;
    }

    [HttpPost("readings")]
    public async Task<IActionResult> Ingest([FromBody] IotReadingRequest request, CancellationToken ct)
    {
        var description = $"قراءة من مستشعر {request.SensorId}: {request.ReadingType} = {request.Value} ({request.Unit})";

        if (description.Length < 10)
            return BadRequest("Description too short.");

        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        var type = await _db.IncidentTypes.FirstOrDefaultAsync(t => t.Id == request.IncidentTypeId, ct);
        if (type is null)
            return BadRequest("Unknown incident type.");

        var result = await _reports.CreateAsync(actor, new CreateReportRequest(
            Channel: "IoT",
            ReporterName: $"Sensor:{request.SensorId}",
            ReporterContact: request.SensorId,
            IncidentTypeId: request.IncidentTypeId,
            Description: description,
            Address: request.Address,
            Lat: request.Lat,
            Lon: request.Lon), ct);

        return Ok(new
        {
            report = result.Report.Id,
            reference = result.Report.ReferenceNo,
            status = result.Report.VerificationStatus.ToString(),
            similar = result.SimilarReports.Count,
        });
    }
}

public sealed record IotReadingRequest(
    string SensorId,
    string ReadingType,
    double Value,
    string? Unit,
    Guid IncidentTypeId,
    string? Address,
    decimal? Lat,
    decimal? Lon);