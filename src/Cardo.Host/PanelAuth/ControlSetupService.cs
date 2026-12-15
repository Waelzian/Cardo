using System.Net;
using System.Text;
using System.Text.Json;
using Cardo.Data;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 初始化编排：控制面设置写控制库，管理员/签名密钥/面板客户端与身份设置写 IdP。
/// 两边都成功后，面板才能通过 OIDC 登录。
/// </summary>
public sealed class ControlSetupService(
    CardoDbContext db,
    PlatformSettingsStore settings,
    IInitializationState initialization,
    IdpProxyClient idp,
    BreakGlassService breakGlass,
    AuditEventWriter audit,
    SmtpSecretProtector smtpSecrets,
    IOptions<PanelOptions> panelOptions,
    IClock clock,
    ILogger<ControlSetupService> logger)
{
    public async Task<ControlSetupStatusResponse> GetStatusAsync(
        bool includeDiagnostics,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var controlInitialized = await initialization.IsInitializedAsync(cancellationToken);
        var snapshot = await settings.GetAsync(cancellationToken);
        var platformName = string.IsNullOrWhiteSpace(snapshot.PlatformName) ? "Cardo" : snapshot.PlatformName;

        try
        {
            using var response = await idp.SendServiceAsync(
                HttpMethod.Get,
                "/api/internal/setup/status",
                content: null,
                request,
                cancellationToken);

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            return new ControlSetupStatusResponse(
                controlInitialized,
                GetBool(root, "initialized"),
                GetBool(root, "databaseConnected"),
                idp.Issuer,
                GetString(root, "platformName") ?? platformName,
                GetString(root, "error"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "读取 IdP 初始化状态失败。");

            return new ControlSetupStatusResponse(
                controlInitialized,
                IdpInitialized: false,
                IdpReachable: false,
                IdpIssuer: idp.Issuer,
                platformName,
                includeDiagnostics ? ex.Message : "身份服务不可用。");
        }
    }

    public async Task<ControlSetupCompleteResponse> CompleteAsync(
        ControlSetupCompleteRequest request,
        HttpRequest source,
        string? ip,
        CancellationToken cancellationToken)
    {
        var errors = Validate(request);

        if (errors.Count > 0)
        {
            throw new SetupValidationException(errors);
        }

        var configuredBaseUrl = panelOptions.Value.NormalizedPublicBaseUrl();
        var requestedBaseUrl = CardoUrl.RequireOrigin(request.PublicBaseUrl, "publicBaseUrl");

        if (!string.Equals(configuredBaseUrl, requestedBaseUrl, StringComparison.Ordinal))
        {
            throw new SetupValidationException(new Dictionary<string, string[]>
            {
                ["publicBaseUrl"] =
                [
                    "访问地址必须与部署配置 Panel:PublicBaseUrl 一致；如需更换地址，请先修改配置并重启面板。",
                ],
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 串行化并发初始化，并在锁内二次检查控制面是否已初始化。
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtext('cardo.control.setup'))",
            cancellationToken);

        if (await initialization.IsInitializedAsync(cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw BusinessErrorException.Conflict("already_initialized", "控制面已完成初始化。");
        }

        var idpRequest = new IdpSetupCompleteRequest(
            request.PlatformName.Trim(),
            request.UserName.Trim(),
            request.Email?.Trim(),
            request.DisplayName?.Trim(),
            request.Password,
            request.Smtp,
            panelOptions.Value.Oidc.ClientId,
            panelOptions.Value.Oidc.ClientSecret,
            configuredBaseUrl);

        var payload = JsonSerializer.Serialize(idpRequest);
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");

        IdpSetupCompleteResponse identity;

        using (var response = await idp.SendServiceAsync(
                   HttpMethod.Post,
                   "/api/internal/setup/complete",
                   content,
                   source,
                   cancellationToken))
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                await transaction.RollbackAsync(cancellationToken);
                throw new BusinessErrorException(
                    StatusCodes.Status409Conflict,
                    "idp_already_initialized",
                    "身份服务已完成初始化但控制面尚未初始化；请在本机执行 cardo admin recover-setup 完成恢复。");
            }

            if (!response.IsSuccessStatusCode)
            {
                var mapped = DownstreamErrorMapper.Map(response, body);
                var details = mapped.Details is null
                    ? null
                    : new Dictionary<string, object?>(mapped.Details);

                if (!string.IsNullOrWhiteSpace(mapped.TraceId))
                {
                    details ??= new Dictionary<string, object?>();
                    details[Cardo.Shared.Errors.ApiErrorDetailKeys.UpstreamTraceId] = mapped.TraceId;
                }

                await transaction.RollbackAsync(cancellationToken);
                throw new BusinessErrorException(
                    mapped.StatusCode,
                    mapped.Code == Cardo.Shared.Errors.ApiErrorCodes.DownstreamError
                        ? "idp_setup_failed"
                        : mapped.Code,
                    mapped.Message,
                    mapped.FieldErrors,
                    details);
            }

            identity = JsonSerializer.Deserialize<IdpSetupCompleteResponse>(body, JsonOptions)
                       ?? throw new BusinessErrorException(
                           StatusCodes.Status502BadGateway,
                           "idp_setup_failed",
                           "身份服务初始化响应无效。");
        }

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = request.PlatformName.Trim(),
            [PlatformSettingKeys.PublicBaseUrl] = configuredBaseUrl,
            [PlatformSettingKeys.InitializedAt] = clock.UtcNow.ToString("O"),
        };

        if (request.Smtp is { Enabled: true } smtp)
        {
            values[PlatformSettingKeys.SmtpEnabled] = "true";
            values[PlatformSettingKeys.SmtpHost] = smtp.Host!.Trim();
            values[PlatformSettingKeys.SmtpPort] = (smtp.Port ?? 587).ToString();
            values[PlatformSettingKeys.SmtpUser] = smtp.User;
            values[PlatformSettingKeys.SmtpFrom] = smtp.From!.Trim();
            values[PlatformSettingKeys.SmtpUseStartTls] = smtp.UseStartTls ? "true" : "false";

            if (!string.IsNullOrWhiteSpace(smtp.Password))
            {
                values[PlatformSettingKeys.SmtpPassword] = smtpSecrets.Protect(smtp.Password);
            }
        }

        await settings.SaveAsync(values, identity.UserId, cancellationToken);

        // 初始化时必留本地恢复入口：未指定则生成一次性口令，只在本次响应中返回。
        var generatedBreakGlass = string.IsNullOrWhiteSpace(request.BreakGlassPassword)
            ? SecureTokens.Create(24)
            : null;
        await breakGlass.RotateAsync(
            request.BreakGlassPassword ?? generatedBreakGlass!,
            identity.UserId,
            cancellationToken);

        await audit.WriteAsync(
            "platform.initialized",
            identity.UserId,
            identity.UserName,
            "platform",
            null,
            JsonSerializer.Serialize(new { idp_user = identity.UserId }),
            ip,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new ControlSetupCompleteResponse(
            identity.UserId,
            identity.UserName,
            identity.DisplayName,
            idp.Issuer,
            generatedBreakGlass);
    }

    private static Dictionary<string, string[]> Validate(ControlSetupCompleteRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.PlatformName)
            || request.PlatformName.Trim().Length > CardoLimits.PlatformNameMaxLength)
        {
            errors["platformName"] = ["平台名称不能为空且不能超过长度上限。"];
        }

        if (!Uri.TryCreate(request.PublicBaseUrl?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.AbsolutePath is not ("" or "/")
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            errors["publicBaseUrl"] = ["控制面访问地址必须是纯 http/https origin，不能包含路径、查询或片段。"];
        }

        if (string.IsNullOrWhiteSpace(request.UserName)
            || request.UserName.Trim().Length is < 3 or > CardoLimits.UserNameMaxLength)
        {
            errors["userName"] = ["登录名长度不合法。"];
        }

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
        {
            errors["password"] = ["初始密码不能少于 8 个字符。"];
        }

        if (!string.IsNullOrWhiteSpace(request.BreakGlassPassword)
            && request.BreakGlassPassword.Length < 12)
        {
            errors["breakGlassPassword"] = ["本地恢复口令不能少于 12 个字符。"];
        }

        if (request.Smtp is { Enabled: true }
            && (string.IsNullOrWhiteSpace(request.Smtp.Host) || string.IsNullOrWhiteSpace(request.Smtp.From)))
        {
            errors["smtp.host"] = ["启用邮件时必须填写服务器地址与发件人。"];
        }

        return errors;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static string? GetString(JsonElement root, string property)
        => root.TryGetProperty(property, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    private static bool GetBool(JsonElement root, string property)
        => root.TryGetProperty(property, out var element)
           && element.ValueKind is JsonValueKind.True or JsonValueKind.False
           && element.GetBoolean();
}
