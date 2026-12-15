internal sealed record MetadataSeed(string Plugin, string Body);

internal static class MetadataSeeds
{
    public static readonly MetadataSeed[] All =
    [
        new("limit-count", """
            {
              "limit_header": "X-RateLimit-Limit",
              "remaining_header": "X-RateLimit-Remaining",
              "reset_header": "X-RateLimit-Reset"
            }
            """),
        new("cors", """
            {
              "allow_origins": {
                "demo": "https://demo.cardo.local",
                "admin": "https://admin.cardo.local"
              }
            }
            """),
        new("oas-validator", """
            {
              "spec_url_ttl": 1800
            }
            """),
    ];
}
