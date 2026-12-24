using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using ECDMS.Api;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Reports;
using ECDMS.Infrastructure.Administration;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Incidents;
using ECDMS.Infrastructure.Reports;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("public-portal", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));
});

var connectionString = builder.Configuration.GetConnectionString("Ecdms")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:Ecdms is missing. Set the ConnectionStrings__Ecdms environment variable.");
builder.Services.AddDbContext<EcdmsDbContext>(
    options => EcdmsDatabase.Configure(options, connectionString));
builder.Services.AddScoped<IIdentityProvider, LocalIdentityProvider>();
builder.Services.AddScoped<IPermissionService, PermissionService>();
builder.Services.AddScoped<IAuditWriter, AuditWriter>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();
builder.Services.AddScoped<IRoleAdminService, RoleAdminService>();
builder.Services.AddScoped<IReferenceDataService, ReferenceDataService>();
builder.Services.AddScoped<ISettingsService, SettingsService>();
builder.Services.AddScoped<IAuditQueryService, AuditQueryService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IIncidentService, IncidentService>();

var apiKey = builder.Configuration["Api:ApiKey"];
if (string.IsNullOrWhiteSpace(apiKey))
{
    throw new InvalidOperationException("Api:ApiKey is missing. Set the Api__ApiKey environment variable.");
}

var integrationActorId = RequireActorId(builder.Configuration, "Api:IntegrationActorId");
var publicIntakeActorId = RequireActorId(builder.Configuration, "Api:PublicIntakeActorId");
builder.Services.AddSingleton(new ApiActors(integrationActorId, publicIntakeActorId));

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.Use(async (ctx, next) =>
{
    var isPublicIncidentTypeLookup =
        HttpMethods.IsGet(ctx.Request.Method)
        && string.Equals(ctx.Request.Path.Value, "/api/public/incident-types", StringComparison.OrdinalIgnoreCase);
    var isPublicReportSubmission =
        HttpMethods.IsPost(ctx.Request.Method)
        && string.Equals(ctx.Request.Path.Value, "/api/public/reports", StringComparison.OrdinalIgnoreCase);
    var isHealthCheck =
        HttpMethods.IsGet(ctx.Request.Method)
        && string.Equals(ctx.Request.Path.Value, "/api/health", StringComparison.OrdinalIgnoreCase);
    var isApiRequest = ctx.Request.Path.StartsWithSegments("/api");

    if (isApiRequest && !isPublicIncidentTypeLookup && !isPublicReportSubmission)
    {
        var provided = ctx.Request.Headers["X-API-Key"].ToString();
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(provided),
                Encoding.UTF8.GetBytes(apiKey)))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (!isHealthCheck)
        {
            var actorIsAvailable = await ctx.RequestServices.GetRequiredService<EcdmsDbContext>()
                .Users
                .AsNoTracking()
                .AnyAsync(user => user.Id == integrationActorId
                    && user.IsActive && !user.IsArchived && !user.IsDemo,
                    ctx.RequestAborted);
            if (!actorIsAvailable)
            {
                ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }
        }

        ctx.Items[ApiActor.ItemKey] = integrationActorId;
    }

    await next();
});

app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.Run();

static Guid RequireActorId(IConfiguration configuration, string key)
{
    var value = configuration[key];
    if (!Guid.TryParse(value, out var actorId) || actorId == Guid.Empty)
    {
        throw new InvalidOperationException(
            $"{key} is missing or invalid. Configure it with the ID of an active, least-privileged service user.");
    }

    return actorId;
}