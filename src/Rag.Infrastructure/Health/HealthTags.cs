namespace Rag.Infrastructure.Health;

public static class HealthTags
{
    /// <summary>Checks that must pass before the app should receive traffic.</summary>
    public const string Ready = "ready";
}
