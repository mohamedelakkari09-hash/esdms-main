using System.Text.Json;
using ECDMS.Application.Administration;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Ecdms.PasswordReset <path-to-appsettings.Local.json>");
    return 2;
}

var configPath = Path.GetFullPath(args[0]);
if (!File.Exists(configPath))
{
    Console.Error.WriteLine("Configuration file not found.");
    return 2;
}

using var configuration = JsonDocument.Parse(await File.ReadAllTextAsync(configPath));
if (!configuration.RootElement.TryGetProperty("ConnectionStrings", out var connectionStrings)
    || !connectionStrings.TryGetProperty("Ecdms", out var connectionElement)
    || string.IsNullOrWhiteSpace(connectionElement.GetString()))
{
    Console.Error.WriteLine("ConnectionStrings:Ecdms is missing from the configuration file.");
    return 2;
}

var connectionString = connectionElement.GetString()!;
var connection = new NpgsqlConnectionStringBuilder(connectionString);
Console.WriteLine($"Target database: {connection.Host}:{connection.Port}/{connection.Database}");
Console.Write("Type the database name shown above to continue: ");
if (!string.Equals(Console.ReadLine(), connection.Database, StringComparison.Ordinal))
{
    Console.Error.WriteLine("Confirmation did not match; no changes were made.");
    return 2;
}

Console.Write("Administrator username: ");
var username = CredentialsPolicy.NormalizeUsername(Console.ReadLine());
CredentialsPolicy.EnsureValidUsername(username);

var password = ReadPassword("New password: ");
CredentialsPolicy.EnsureValidPassword(password);
var confirmation = ReadPassword("Repeat new password: ");
if (!string.Equals(password, confirmation, StringComparison.Ordinal))
{
    Console.Error.WriteLine("The passwords did not match; no changes were made.");
    return 2;
}

Console.WriteLine("Close ECDMS on all workstations before continuing.");
Console.Write("Type RESET to apply the password reset: ");
if (!string.Equals(Console.ReadLine(), "RESET", StringComparison.Ordinal))
{
    Console.Error.WriteLine("Confirmation did not match; no changes were made.");
    return 2;
}

await using var db = new EcdmsDbContext(EcdmsDatabase.CreateOptions(connectionString));
await using var transaction = await db.Database.BeginTransactionAsync();

var user = await db.Users
    .Include(candidate => candidate.UserRoles)
    .ThenInclude(userRole => userRole.Role)
    .SingleOrDefaultAsync(candidate => candidate.Username == username);

if (user is null || user.IsArchived || !user.IsActive
    || !user.UserRoles.Any(userRole => userRole.Role?.Code == "sys_admin"))
{
    Console.Error.WriteLine("An active, non-archived sys_admin account with that username was not found.");
    return 3;
}

var now = DateTimeOffset.UtcNow;
var previousFailedAttempts = user.FailedAttempts;
var previousLockedUntil = user.LockedUntil;

user.PasswordHash = PasswordHasher.Hash(password);
user.FailedAttempts = 0;
user.LockedUntil = null;
user.UpdatedAt = now;
user.UpdatedBy = null;

var sessions = await db.UserSessions
    .Where(session => session.UserId == user.Id && session.RevokedAt == null)
    .ToListAsync();
foreach (var session in sessions)
{
    session.RevokedAt = now;
}

db.AuditLogs.Add(new AuditLog
{
    Id = Guid.NewGuid(),
    At = now,
    Username = "offline-recovery",
    Action = "user.password_reset_offline",
    EntityType = "User",
    EntityId = user.Id.ToString(),
    Before = JsonSerializer.Serialize(new
    {
        FailedAttempts = previousFailedAttempts,
        LockedUntil = previousLockedUntil,
    }),
    After = JsonSerializer.Serialize(new
    {
        FailedAttempts = user.FailedAttempts,
        user.LockedUntil,
        RevokedSessions = sessions.Count,
    }),
    Reason = "Operator-initiated local password recovery.",
});

await db.SaveChangesAsync();
await transaction.CommitAsync();

Console.WriteLine($"Password reset completed for '{user.Username}'. Failed-attempt lock cleared; active sessions revoked.");
return 0;

static string ReadPassword(string prompt)
{
    Console.Write(prompt);
    var characters = new List<char>();

    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return new string(characters.ToArray());
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (characters.Count > 0)
            {
                characters.RemoveAt(characters.Count - 1);
            }

            continue;
        }

        if (!char.IsControl(key.KeyChar))
        {
            characters.Add(key.KeyChar);
        }
    }
}
