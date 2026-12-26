namespace ResolveDesk.WebAPI.Options;

public sealed class CorsOptions
{
    public const string SectionName = "Cors";
    public const string FrontendPolicyName = "FrontendCorsPolicy";

    public string[] AllowedOrigins { get; set; } = [];
}
