using ECDMS.Application.Reports;
using ECDMS.Domain.Enums;
using ECDMS.Api;
using ECDMS.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ReportsController : ControllerBase
{
    private readonly IReportService _reports;
    private readonly EcdmsDbContext _db;

    public ReportsController(IReportService reports, EcdmsDbContext db)
    {
        _reports = reports;
        _db = db;
    }

    [HttpPost]
    public async Task<IActionResult> Submit([FromBody] ReportIntakeRequest request, CancellationToken ct)
    {
        var validation = Validate(request);
        if (validation is not null)
            return BadRequest(validation);

        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        if (!await _db.IncidentTypes.AnyAsync(t => t.Id == request.IncidentTypeId, ct))
            return BadRequest("Unknown incident type.");

        var result = await _reports.CreateAsync(actor, new CreateReportRequest(
            Channel: request.Channel ?? "External",
            ReporterName: request.ReporterName,
            ReporterContact: request.ReporterContact,
            IncidentTypeId: request.IncidentTypeId,
            Description: request.Description ?? request.Title,
            Address: request.Address,
            Lat: request.Lat is null ? (decimal?)null : (decimal)(double)request.Lat,
            Lon: request.Lon is null ? (decimal?)null : (decimal)(double)request.Lon), ct);

        return Ok(new
        {
            report = result.Report.Id,
            reference = result.Report.ReferenceNo,
            status = result.Report.VerificationStatus.ToString(),
            similar = result.SimilarReports.Count,
        });
    }

    [HttpPost("bulk")]
    public async Task<IActionResult> SubmitBulk([FromBody] List<ReportIntakeRequest> requests, CancellationToken ct)
    {
        if (requests is null || requests.Count == 0)
            return BadRequest("At least one report is required.");

        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        var results = new List<object>();
        var ok = 0;
        foreach (var r in requests)
        {
            var validation = Validate(r);
            if (validation is not null)
            {
                results.Add(new { ok = false, error = validation });
                continue;
            }

            if (!await _db.IncidentTypes.AnyAsync(t => t.Id == r.IncidentTypeId, ct))
            {
                results.Add(new { ok = false, error = "Unknown incident type." });
                continue;
            }

            var result = await _reports.CreateAsync(actor, new CreateReportRequest(
                Channel: r.Channel ?? "External",
                ReporterName: r.ReporterName,
                ReporterContact: r.ReporterContact,
                IncidentTypeId: r.IncidentTypeId,
                Description: r.Description ?? r.Title,
            Address: r.Address,
            Lat: r.Lat is null ? (decimal?)null : (decimal)(double)r.Lat,
            Lon: r.Lon is null ? (decimal?)null : (decimal)(double)r.Lon), ct);

            ok++;
            results.Add(new
            {
                ok = true,
                report = result.Report.Id,
                reference = result.Report.ReferenceNo,
                status = result.Report.VerificationStatus.ToString(),
            });
        }

        return Ok(new { accepted = ok, total = requests.Count, results });
    }

    [HttpPost("{id:guid}/convert")]
    public async Task<IActionResult> Convert(Guid id, [FromBody] ConvertIncidentRequest request, CancellationToken ct)
    {
        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        if (!Enum.TryParse<SeverityLevel>(request.Severity, ignoreCase: true, out var severity))
            return BadRequest("Severity must be Low, Medium, High or Critical.");

        var result = await _reports.ConvertToIncidentAsync(actor, id, new ConvertReportRequest(
            Title: request.Title,
            Severity: severity,
            Description: request.Description,
            Address: request.Address,
            Lat: request.Lat,
            Lon: request.Lon), ct);

        return Ok(new
        {
            report = result.Id,
            reference = result.ReferenceNo,
            incident = result.IncidentId,
            incidentReference = result.IncidentReferenceNo,
            status = result.VerificationStatus.ToString(),
        });
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int take = 20, CancellationToken ct = default)
    {
        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        var all = await _reports.ListAsync(actor, ct);
        return Ok(all.Take(Math.Clamp(take, 1, 100)).Select(ToDto));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var actor = ApiActor.GetAuthenticatedUserId(HttpContext);

        var report = await _reports.GetAsync(actor, id, ct);
        return Ok(ToDto(report));
    }

    private static string? Validate(ReportIntakeRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Title))
            return "Title is required.";
        var description = r.Description ?? r.Title;
        if (description is null || description.Trim().Length < 10)
            return "Description must be at least 10 characters.";
        return null;
    }

    private static object ToDto(ReportView r) => new
    {
        r.Id,
        r.ReferenceNo,
        r.ReceivedAt,
        r.Channel,
        r.ReporterName,
        r.ReporterContact,
        r.IncidentTypeId,
        r.TypeName,
        r.Description,
        r.Address,
        r.Lat,
        r.Lon,
        r.CompletenessScore,
        r.VerificationStatus,
        r.IncidentId,
        r.IncidentReferenceNo,
        r.DecisionReason,
    };
}

public sealed record ReportIntakeRequest(
    string Title,
    string? Description,
    Guid IncidentTypeId,
    string? Channel,
    string? ReporterName,
    string? ReporterContact,
    string? Address,
    decimal? Lat,
    decimal? Lon);

public sealed record ConvertIncidentRequest(
    string Title,
    string? Severity,
    string? Description,
    string? Address,
    decimal? Lat,
    decimal? Lon);
