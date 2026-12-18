using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Cli;

/// <summary>控制面主机上的 break-glass 命令。所有操作均写审计，不提供远程入口。</summary>
public static partial class CliCommands
{
    public static async Task<int> CreateUserAsync(IServiceProvider services, CliOptions options)
    {
        var name = Require(options, "user");
        var password = Require(options, "password");
        var display = options.Get("display") ?? name;
        var roles = (options.Get("role") ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var db = services.GetRequiredService<IdpDbContext>();
        var users = services.GetRequiredService<UserService>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var cancellationToken = CancellationToken.None;

        if (await users.FindByUserNameAsync(name, cancellationToken) is not null)
        {
            throw new InvalidOperationException($"用户已存在：{name}");
        }

        var user = await users.CreateAsync(name, null, display, password, cancellationToken);
        var assigned = new List<string>();
        foreach (var role in roles)
        {
            var normalized = RoleService.Normalize(role);
            var row = await db.Roles.FirstOrDefaultAsync(
                x => x.NormalizedName == normalized,
                cancellationToken)
                ?? throw new InvalidOperationException($"找不到角色：{role}");

            db.RoleAssignments.Add(new RoleAssignment
            {
                Id = Guid.CreateVersion7(),
                RoleId = row.Id,
                UserId = user.Id,
                CreatedAt = clock.UtcNow,
            });
            assigned.Add(row.Name);
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "user.created",
            null,
            "cardo-cli",
            "user",
            user.Id.ToString(),
            JsonSerializer.Serialize(new { user.UserName, roles = assigned, source = "cli" }),
            null,
            cancellationToken,
            actorType: "system");

        Console.WriteLine($"已创建用户 {user.UserName}；角色：{(assigned.Count == 0 ? "无" : string.Join(',', assigned))}");
        return 0;
    }

    public static async Task<int> UnlockAsync(IServiceProvider services, CliOptions options)
    {
        var name = Require(options, "user");
        var db = services.GetRequiredService<IdpDbContext>();
        var users = services.GetRequiredService<UserService>();
        var audit = services.GetRequiredService<IdpAuditEventWriter>();
        var clock = services.GetRequiredService<IClock>();
        var cancellationToken = CancellationToken.None;

        var user = await users.FindByUserNameAsync(name, cancellationToken)
                   ?? throw new InvalidOperationException($"找不到用户：{name}");

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.MfaFailedCount = 0;
        user.MfaLockedUntil = null;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "user.unlocked",
            null,
            "cardo-cli",
            "user",
            user.Id.ToString(),
            """{"source":"cli"}""",
            null,
            cancellationToken,
            actorType: "system");

        Console.WriteLine($"已解除 {user.UserName} 的登录与 MFA 锁定。");
        return 0;
    }

    private static async Task InvalidateAuthStateAsync(
        IServiceProvider services,
        string scope,
        Guid? userId = null,
        string? clientId = null,
        CancellationToken cancellationToken = default)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var baseUrlRaw = configuration["Idp:InternalUrl"];
        if (string.IsNullOrWhiteSpace(baseUrlRaw))
        {
            baseUrlRaw = configuration["Idp:Issuer"];
        }

        var token = configuration["Idp:InternalApiToken"];
        if (string.IsNullOrWhiteSpace(baseUrlRaw) || string.IsNullOrWhiteSpace(token))
        {
            Console.Error.WriteLine("警告：缺少 Idp__InternalUrl/Idp__Issuer 或 Idp__InternalApiToken，无法通知运行中的 IdP 失效缓存。");
            return;
        }

        try
        {
            var baseUrl = CardoUrl.RequireOrigin(baseUrlRaw, "Idp:InternalUrl");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                baseUrl + "/api/internal/auth-state/invalidate")
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { scope, user_id = userId, client_id = clientId }),
                    Encoding.UTF8,
                    "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                Console.Error.WriteLine(
                    $"警告：IdP 认证状态缓存失效返回 {(int)response.StatusCode}；若 IdP 正在运行，请重启 IdP。");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.Error.WriteLine($"警告：无法通知 IdP 失效缓存（{ex.Message}）；若 IdP 正在运行，请重启 IdP。");
        }
    }

    private static string Require(CliOptions options, string name)
    {
        var value = options.Get(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CliUsageException($"缺少 --{name}。\n\n{CliOptions.Usage}");
        }

        return value;
    }
}
