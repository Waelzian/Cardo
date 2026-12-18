using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Cli;

public static partial class CliCommands
{
    /// <summary>本机修复面板 OIDC 客户端：强制按 Host 配置恢复密钥与系统客户端属性。</summary>
    public static async Task<int> RepairPanelClientAsync(IServiceProvider services, CliOptions options)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var clientId = configuration["Panel:Oidc:ClientId"]
                       ?? Environment.GetEnvironmentVariable("Panel__Oidc__ClientId");
        var clientSecret = configuration["Panel:Oidc:ClientSecret"]
                           ?? Environment.GetEnvironmentVariable("Panel__Oidc__ClientSecret");
        var publicBaseUrlRaw = configuration["Panel:PublicBaseUrl"]
                               ?? Environment.GetEnvironmentVariable("Panel__PublicBaseUrl");

        if (string.IsNullOrWhiteSpace(clientId)
            || string.IsNullOrWhiteSpace(clientSecret)
            || string.IsNullOrWhiteSpace(publicBaseUrlRaw))
        {
            throw new InvalidOperationException(
                "缺少 Panel__Oidc__ClientId、Panel__Oidc__ClientSecret 或 Panel__PublicBaseUrl。");
        }

        var publicBaseUrl = CardoUrl.RequireOrigin(publicBaseUrlRaw, "Panel:PublicBaseUrl");
        var panelClients = services.GetRequiredService<IdpPanelClientService>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var cancellationToken = CancellationToken.None;

        var result = await panelClients.EnsureAsync(
            new PanelClientRegistration(clientId, clientSecret, publicBaseUrl),
            actorId: null,
            allowSecretUpdate: true,
            cancellationToken);

        await audit.WriteAsync(
            "oidc.client.panel.repaired",
            null,
            "cardo-cli",
            "oidc_client",
            clientId,
            JsonSerializer.Serialize(new
            {
                source = "cli",
                created = result.Created,
                secretMatched = result.SecretMatched,
            }),
            null,
            cancellationToken,
            actorType: "system");

        await InvalidateAuthStateAsync(
            services,
            "client",
            clientId: clientId,
            cancellationToken: cancellationToken);

        Console.WriteLine(
            $"面板客户端 {clientId} 已恢复（{(result.Created ? "新建" : "更新")}，密钥{(result.SecretMatched ? "一致" : "已重置")}）。");
        return 0;
    }

    /// <summary>IdP 已初始化但控制面未初始化时的本机恢复入口；不接受网络匿名调用。</summary>
    public static async Task<int> RecoverSetupAsync(IServiceProvider services, CliOptions options)
    {
        var db = services.GetRequiredService<CardoDbContext>();
        var settings = services.GetRequiredService<PlatformSettingsStore>();
        var idpState = services.GetRequiredService<IIdpInitializationState>();
        var hasher = services.GetRequiredService<Argon2PasswordHasher>();
        var audit = services.GetRequiredService<AuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var cancellationToken = CancellationToken.None;

        if (!await idpState.IsInitializedAsync(cancellationToken))
        {
            throw new InvalidOperationException("身份服务尚未初始化，不能执行 recover-setup；请先完成初始化向导。");
        }

        var platformName = options.Get("platform-name")
                           ?? configuration["Platform:Name"]
                           ?? "Cardo";
        platformName = platformName.Trim();
        if (platformName.Length is < 1 or > CardoLimits.PlatformNameMaxLength)
        {
            throw new InvalidOperationException("平台名称长度不合法。");
        }

        var publicBaseUrl = CardoUrl.RequireOrigin(
            configuration["Panel:PublicBaseUrl"] ?? Environment.GetEnvironmentVariable("Panel__PublicBaseUrl"),
            "Panel:PublicBaseUrl");

        string? providedPassword = null;
        if (options.Has("stdin"))
        {
            providedPassword = Console.In.ReadLine();
            if (string.IsNullOrWhiteSpace(providedPassword) || providedPassword.Length < 12)
            {
                throw new InvalidOperationException("从标准输入读取的本地恢复口令不能少于 12 个字符。");
            }
        }

        var generated = providedPassword is null ? SecureTokens.Create(24) : null;
        var password = providedPassword ?? generated!;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtext('cardo.control.setup'))",
            cancellationToken);

        if (await db.PlatformSettings
                .AsNoTracking()
                .AnyAsync(x => x.Key == PlatformSettingKeys.InitializedAt, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new InvalidOperationException("控制面已完成初始化，不需要执行 recover-setup。");
        }

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = platformName,
            [PlatformSettingKeys.PublicBaseUrl] = publicBaseUrl,
            [PlatformSettingKeys.InitializedAt] = clock.UtcNow.ToString("O"),
        };

        await settings.SaveAsync(values, null, cancellationToken);

        var row = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);
        if (row is null)
        {
            row = new BreakGlassCredential { Id = 1 };
            db.BreakGlassCredentials.Add(row);
        }

        row.PasswordHash = hasher.Hash(password);
        row.Enabled = true;
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = null;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "platform.recovered",
            null,
            "cardo-cli",
            "platform",
            null,
            JsonSerializer.Serialize(new { source = "cli", idp_initialized = true }),
            null,
            cancellationToken,
            actorType: "system");

        await transaction.CommitAsync(cancellationToken);

        Console.WriteLine("控制面初始化状态已恢复，本地恢复口令已写入并启用。");
        if (generated is not null)
        {
            Console.WriteLine($"本地恢复口令（只显示一次，请立即保存）：{generated}");
        }

        return 0;
    }

    /// <summary>本机轮换/禁用/启用 break-glass 口令。</summary>
    public static async Task<int> BreakGlassAsync(IServiceProvider services, CliOptions options)
    {
        var action = options.Action;
        if (action is not ("rotate" or "disable" or "enable"))
        {
            throw new CliUsageException(CliOptions.Usage);
        }

        var db = services.GetRequiredService<CardoDbContext>();
        var hasher = services.GetRequiredService<Argon2PasswordHasher>();
        var audit = services.GetRequiredService<AuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var cancellationToken = CancellationToken.None;

        if (action == "rotate")
        {
            string? providedPassword = null;
            if (options.Has("stdin"))
            {
                providedPassword = Console.In.ReadLine();
                if (string.IsNullOrWhiteSpace(providedPassword) || providedPassword.Length < 12)
                {
                    throw new InvalidOperationException("从标准输入读取的本地恢复口令不能少于 12 个字符。");
                }
            }

            var generated = providedPassword is null ? SecureTokens.Create(24) : null;
            var password = providedPassword ?? generated!;

            var row = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);
            if (row is null)
            {
                row = new BreakGlassCredential { Id = 1 };
                db.BreakGlassCredentials.Add(row);
            }

            row.PasswordHash = hasher.Hash(password);
            row.Enabled = true;
            row.UpdatedAt = clock.UtcNow;
            row.UpdatedBy = null;
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "platform.breakglass.rotated",
                null,
                "cardo-cli",
                "platform",
                "break-glass",
                JsonSerializer.Serialize(new { source = "cli", generated = generated is not null }),
                null,
                cancellationToken,
                actorType: "system");

            Console.WriteLine("本地恢复口令已轮换并启用。");
            if (generated is not null)
            {
                Console.WriteLine($"新的本地恢复口令（只显示一次，请立即保存）：{generated}");
            }

            return 0;
        }

        var existing = await db.BreakGlassCredentials.FirstOrDefaultAsync(x => x.Id == 1, cancellationToken)
                       ?? throw new InvalidOperationException("本地恢复口令尚未初始化。");
        existing.Enabled = action == "enable";
        existing.UpdatedAt = clock.UtcNow;
        existing.UpdatedBy = null;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            action == "enable" ? "platform.breakglass.enabled" : "platform.breakglass.disabled",
            null,
            "cardo-cli",
            "platform",
            "break-glass",
            """{"source":"cli"}""",
            null,
            cancellationToken,
            actorType: "system");

        Console.WriteLine($"本地恢复口令已{(existing.Enabled ? "启用" : "禁用")}。");
        return 0;
    }
}
