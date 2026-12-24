# ECDMS administrator password recovery

Use this local recovery utility only when no active `sys_admin` can sign in.
Close ECDMS on all workstations first. The tool uses the application's existing
`ConnectionStrings:Ecdms` setting, requires confirmation of the target database,
and prompts for a new password without echoing it or putting it in command-line
arguments.

From the repository root, run:

```powershell
dotnet run --project .\tools\Ecdms.PasswordReset\Ecdms.PasswordReset.csproj -- "C:\ECDMS-Build\appsettings.Local.json"
```

The password must satisfy the application's credential policy. The tool only
resets an existing active, non-archived `sys_admin`; it clears the failed-login
lock, revokes that account's active sessions, and writes an append-only audit
record. It does not create accounts, change roles, or enable disabled accounts.
After recovery, rotate the database credential if it has been exposed in logs.
