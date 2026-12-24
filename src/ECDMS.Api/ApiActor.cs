namespace ECDMS.Api;

internal static class ApiActor
{
    internal const string ItemKey = "AuthenticatedUserId";

    internal static Guid GetAuthenticatedUserId(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) && value is Guid id
            ? id
            : throw new InvalidOperationException("The request has no authenticated API actor.");
}

public sealed record ApiActors(Guid IntegrationActorId, Guid PublicIntakeActorId);
