internal sealed record CredentialSeed(
    string Username,
    string Name,
    string Key,
    int ValidDays,
    bool Expired = false,
    bool Revoked = false);

internal static class CredentialSeeds
{
    public static CredentialSeed[] For(string stage)
    {
        var prefix = stage == "staging" ? "cardo_stg" : "cardo_dev";

        return
        [
            new("partner_orders", "订单系统生产密钥", $"{prefix}_orders_2026_9f3a7c1e", 180),
            new("partner_reports", "报表系统生产密钥", $"{prefix}_reports_2026_4b8d2f6a", 180),
            new("internal_batch", "批处理任务密钥", $"{prefix}_batch_2026_7c1e5a9d", 90),
            new("partner_reports", "报表系统过期密钥", $"{prefix}_reports_expired_2026", 1, Expired: true),
            new("internal_batch", "批处理已撤销密钥", $"{prefix}_batch_revoked_2026", 90, Revoked: true),
        ];
    }
}
