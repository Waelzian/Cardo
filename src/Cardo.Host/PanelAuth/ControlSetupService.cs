using System.Net;
using System.Text;
using System.Text.Json;
using Cardo.Identity.Contracts;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Host.PanelAuth;

public sealed record ControlSetupStatusResponse(
    bool ControlInitialized,
    bool IdpInitialized,
    bool IdpReachable,
    string? IdpIssuer,
    string PlatformName,
    string? Error);

public sealed record ControlSetupCompleteRequest(
    string PlatformName,
    string PublicBaseUrl,
    string UserName,
    string? Email,
    string? DisplayName,
    string Password,
    SmtpSettingsInput? Smtp);

public sealed record ControlSetupCompleteResponse(
    Guid UserId,
    string UserName,
    string DisplayName,
    string Issuer);

/// <summary>
/// 初始化编排：控制面设置写控制库，管理员/签名密钥/面板客户端与身份设置写 IdP。
/// 两边都成功后，面板才能通过 OIDC 登录。
/// </summary>
public sealed class ControlSetupService(
    PlatformSettingsStore settings,
    IInitializationState initialization,
    IdpProxyClient idp,
    BreakGlassService breakGlass,
    AuditEventWriter audit,
    SmtpSecretProtector smtpSecrets,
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

        if (await initialization.IsInitializedAsync(cancellationToken))
        {
            throw BusinessErrorException.Conflict("already_initialized", "控制面已完成初始化。");
        }

        var idpRequest = new IdpSetupCompleteRequest(
            request.PlatformName.Trim(),
            request.UserName.Trim(),
            request.Email?.Trim(),
            request.DisplayName?.Trim(),
            request.Password,
            request.Smtp);

        var payload = JsonSerializer.Serialize(idpRequest);
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");

        IdpSetupCompleteResponse? identity;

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
                // IdP 已初始化（例如上次在控制面写设置前中断）：补写控制面设置即可。
                identity = null;
            }
            else if (!response.IsSuccessStatusCode)
            {
                throw new BusinessErrorException(
                    (int)response.StatusCode,
                    "idp_setup_failed",
                    ParseErrorMessage(body) ?? "身份服务初始化失败。");
            }
            else
            {
                identity = JsonSerializer.Deserialize<IdpSetupCompleteResponse>(body, JsonOptions);
            }
        }

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = request.PlatformName.Trim(),
            [PlatformSettingKeys.PublicBaseUrl] = request.PublicBaseUrl.Trim().TrimEnd('/'),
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

        await settings.SaveAsync(values, identity?.UserId, cancellationToken);
        await breakGlass.EnsureInitializedAsync(cancellationToken);

        await audit.WriteAsync(
            "platform.initialized",
            identity?.UserId,
            identity?.UserName ?? "system",
            "platform",
            null,
            JsonSerializer.Serialize(new { idp_user = identity?.UserId }),
            ip,
            cancellationToken);

        return new ControlSetupCompleteResponse(
            identity?.UserId ?? Guid.Empty,
            identity?.UserName ?? request.UserName.Trim(),
            identity?.DisplayName ?? request.DisplayName?.Trim() ?? request.UserName.Trim(),
            idp.Issuer);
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
            || uri.Scheme is not ("http" or "https"))
        {
            errors["publicBaseUrl"] = ["控制面访问地址必须是完整的 http/https URL。"];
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

        if (request.Smtp is { Enabled: true }
            && (string.IsNullOrWhiteSpace(request.Smtp.Host) || string.IsNullOrWhiteSpace(request.Smtp.From)))
        {
            errors["smtp.host"] = ["启用邮件时必须填写服务器地址与发件人。"];
        }

        return errors;
    }

    private static string? ParseErrorMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
            {
                return message.GetString();
            }

            if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
            {
                return error.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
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

public sealed class SetupValidationException(Dictionary<string, string[]> errors) : Exception("初始化校验失败。")
{
    public Dictionary<string, string[]> Errors { get; } = errors;
}
