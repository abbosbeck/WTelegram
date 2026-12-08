namespace Application.Configuration;

public sealed class SessionOptions
{
    public const string SectionName = "Sessions";

    public int MaxConcurrentSessions { get; set; } = 200;
    public int IdleEvictionMinutes { get; set; } = 15;
}
