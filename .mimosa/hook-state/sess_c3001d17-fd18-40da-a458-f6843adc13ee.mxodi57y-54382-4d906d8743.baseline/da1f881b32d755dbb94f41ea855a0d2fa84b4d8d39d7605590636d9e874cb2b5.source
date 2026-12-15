using System.Text.Json;

namespace Cardo.GatewayControl.Contracts;

public sealed record AgentEnrollmentRequest(
    string Token,
    string Name,
    string? AgentVersion,
    string? Os,
    string? Arch,
    string CsrPem,
    Guid? InstanceId,
    string? RuntimeKind,
    JsonElement? RuntimeManifest);

public sealed record AgentEnrollmentResponse(
    Guid AgentId,
    Guid DeploymentId,
    string CertificatePem,
    string? CaPem,
    int HeartbeatSeconds,
    Guid? InstanceId,
    int? StreamPortRangeStart,
    int? StreamPortRangeEnd,
    string? RuntimeKind);

public sealed record AgentHeartbeatRequest(
    string? AgentVersion,
    string? Os,
    string? Arch,
    JsonElement? Capabilities,
    JsonElement? ManagedPlugins,
    JsonElement? StreamProxy,
    string? ConfigHash,
    string? LastError);

public sealed record AgentHeartbeatResponse(
    DateTimeOffset ServerTime,
    int PendingCommands,
    int? DesiredStreamRevision);

public sealed record AgentClaimRequest(int WaitSeconds);

public sealed record AgentCommandEnvelope(
    Guid Id,
    string Kind,
    DateTimeOffset IssuedAt,
    DateTimeOffset Deadline,
    JsonElement Payload);

public sealed record AgentCommandResultRequest(
    string Status,
    JsonElement? Result,
    string? Error,
    string? ErrorCode = null);

public sealed record AgentRenewRequest(string CsrPem);

public sealed record AgentCertificateResponse(string CertificatePem, DateTimeOffset ExpiresAt);

public sealed record AgentResponse(
    Guid Id,
    Guid DeploymentId,
    string Name,
    string Status,
    string? AgentVersion,
    string? Os,
    string? Arch,
    string Capabilities,
    string? CertificateSerial,
    DateTimeOffset? CertificateExpiresAt,
    DateTimeOffset? LastSeenAt,
    bool Online,
    string? LastError,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? RevokedAt,
    Guid? InstanceId,
    string? InstanceName,
    string? LastErrorCode = null,
    DateTimeOffset? LastErrorAt = null,
    bool ReenrollRequired = false);

public sealed record AgentListResponse(Guid DeploymentId, IReadOnlyList<AgentResponse> Items);

public sealed record AgentEnrollmentTokenResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    string PanelUrl,
    string ServerCertificateSha256);

public sealed record AgentEnrollmentTokenRequest(Guid? InstanceId);

public sealed record AgentEnrollmentInfoResponse(
    string PanelUrl,
    string ServerCertificateSha256,
    string? ServerCertificatePem);

public sealed class GatewayAgentOptions
{
    public const string SectionName = "Gateway:PluginAgents";

    public int HeartbeatSeconds { get; set; } = 15;

    public int OfflineAfterSeconds { get; set; } = 45;

    public int CommandTimeoutSeconds { get; set; } = 300;

    public string PublicUrl { get; set; } = "https://127.0.0.1:5443";
}
