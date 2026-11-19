using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mc609.Gateway.Runtime;

/// <summary>
/// 路由保护策略。YARP 的 metadata 只能放 string，因此强类型策略单独存在快照顶层，
/// 由指纹关联；令牌中间件直接读端点 metadata。
/// </summary>
public sealed record GatewayRoutePolicy(
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyList<string> RequiredScopes,
    bool StripAuthorization)
{
    public bool IsBearer => Protection == "bearer";

    /// <summary>
    /// 策略指纹。Scope 顺序不影响语义，先排序再序列化；只改保护类型或 Scope 也会让
    /// YARP 看到 RouteConfig.Metadata 变化并重建端点。
    /// </summary>
    public static string ComputeFingerprint(
        string protection,
        string? resourceIdentifier,
        IEnumerable<string> requiredScopes,
        bool stripAuthorization)
    {
        var scopes = requiredScopes
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        var canonical = JsonSerializer.Serialize(new
        {
            protection,
            resource = resourceIdentifier,
            requiredScopes = scopes,
            stripAuthorization,
        });

        return "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
            .ToLowerInvariant();
    }

    public static GatewayRoutePolicy FromSnapshot(Configuration.GatewaySnapshotPolicy policy)
        => new(
            policy.Protection,
            policy.Resource,
            policy.RequiredScopes,
            policy.StripAuthorization);
}
