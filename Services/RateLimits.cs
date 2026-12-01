namespace SmartDesk.Api.Services;

// Rate limit policy names, registered in Program.cs and used with [EnableRateLimiting].
public static class RateLimits
{
    public const string Ai = "ai";
    public const string DemoLogin = "demo-login";
}
