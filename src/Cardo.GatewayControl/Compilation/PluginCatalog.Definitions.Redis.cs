using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

public static partial class PluginCatalog
{
    private static PluginField[] RedisFields =>
    [
        When(Text("redis_host", description: "Redis 主机；policy=redis 时必填。"), "policy", "redis"),
        When(Integer("redis_port", min: 1, defaultValue: 6379), "policy", "redis"),
        When(Text("redis_username"), "policy", "redis"),
        When(Text("redis_password", description: "Redis 密码，按密钥保存。"), "policy", "redis"),
        When(Integer("redis_database", min: 0, defaultValue: 0), "policy", "redis"),
        When(Integer("redis_timeout", min: 1, defaultValue: 1000), "policy", "redis"),
        When(Boolean("redis_ssl", false), "policy", "redis"),
        When(Boolean("redis_ssl_verify", false), "policy", "redis"),
        When(Text("redis_server_name"), "policy", "redis"),
        When(Integer("redis_keepalive_timeout", min: 1000, defaultValue: 10000), "policy", "redis"),
        When(Integer("redis_keepalive_pool", min: 1, defaultValue: 100), "policy", "redis"),
    ];

    private static PluginField[] RedisClusterFields =>
    [
        When(
            StringList("redis_cluster_nodes", description: "节点地址，例如 127.0.0.1:6379。"),
            "policy",
            "redis-cluster"),
        When(Text("redis_cluster_name"), "policy", "redis-cluster"),
        When(Text("redis_password", description: "Redis 密码，按密钥保存。"), "policy", "redis-cluster"),
        When(Integer("redis_timeout", min: 1, defaultValue: 1000), "policy", "redis-cluster"),
        When(Boolean("redis_cluster_ssl", false), "policy", "redis-cluster"),
        When(Boolean("redis_cluster_ssl_verify", false), "policy", "redis-cluster"),
        When(
            Integer("redis_keepalive_timeout", min: 1000, defaultValue: 10000),
            "policy",
            "redis-cluster"),
        When(Integer("redis_keepalive_pool", min: 1, defaultValue: 100), "policy", "redis-cluster"),
    ];

    private static PluginField[] RedisSentinelFields =>
    [
        When(
            JsonArrayField("redis_sentinels", description: "哨兵节点数组：[{\"host\":\"…\",\"port\":26379}]。"),
            "policy",
            "redis-sentinel"),
        When(Text("redis_master_name"), "policy", "redis-sentinel"),
        When(
            Enum("redis_role", ["master", "slave"], defaultValue: "master"),
            "policy",
            "redis-sentinel"),
        When(Integer("redis_connect_timeout", min: 1, defaultValue: 1000), "policy", "redis-sentinel"),
        When(Integer("redis_read_timeout", min: 1, defaultValue: 1000), "policy", "redis-sentinel"),
        When(
            Integer("redis_keepalive_timeout", min: 1, defaultValue: 60000),
            "policy",
            "redis-sentinel"),
        When(Integer("redis_database", min: 0, defaultValue: 0), "policy", "redis-sentinel"),
        When(Text("redis_username"), "policy", "redis-sentinel"),
        When(Text("redis_password", description: "Redis 密码，按密钥保存。"), "policy", "redis-sentinel"),
        When(Text("sentinel_username"), "policy", "redis-sentinel"),
        When(
            Text("sentinel_password", description: "哨兵密码，按密钥保存。"),
            "policy",
            "redis-sentinel"),
    ];
}
