using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    public async Task<AgentCommandEnvelope?> ClaimAsync(
        GatewayAgent agent,
        int waitSeconds,
        CancellationToken cancellationToken)
    {
        if (agent.Status != GatewayAgentStatuses.Active)
        {
            return null;
        }

        var timeout = Math.Clamp(waitSeconds, 0, 30);
        var deadline = clock.UtcNow.AddSeconds(timeout);

        while (true)
        {
            var command = await TryClaimAsync(agent, cancellationToken);

            if (command is not null)
            {
                return ToEnvelope(command);
            }

            if (clock.UtcNow >= deadline)
            {
                return null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    public async Task<GatewayAgentCommand> ReportResultAsync(
        GatewayAgent agent,
        Guid commandId,
        AgentCommandResultRequest request,
        CancellationToken cancellationToken)
    {
        var command = await db.GatewayAgentCommands
                          .FirstOrDefaultAsync(
                              x => x.Id == commandId && x.AgentId == agent.Id,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("代理命令");

        if (AgentCommandStatuses.IsTerminal(command.Status))
        {
            return command;
        }

        var now = clock.UtcNow;
        var normalized = (request.Status ?? string.Empty).Trim().ToLowerInvariant();
        var succeeded = normalized == "succeeded";
        var canceled = normalized == "canceled";

        command.Status = canceled
            ? AgentCommandStatuses.Canceled
            : succeeded
                ? AgentCommandStatuses.Succeeded
                : AgentCommandStatuses.Failed;
        command.Result = request.Result is { } result ? Truncate(result.GetRawText(), 20000) : null;
        command.Error = canceled
            ? TrimError(request.Error ?? "命令已取消。", false)
            : TrimError(request.Error, succeeded);
        command.FinishedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        return command;
    }

    public async Task<(byte[] Archive, string FileName)> DownloadPackageAsync(
        GatewayAgent agent,
        Guid versionId,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        var command = await db.GatewayAgentCommands
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == commandId && x.AgentId == agent.Id,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("代理命令");

        if (command.Status is not (AgentCommandStatuses.Claimed or AgentCommandStatuses.Queued))
        {
            throw BusinessErrorException.Conflict("agent_command_invalid", "命令已结束，不能再下载插件包。");
        }

        if (!command.Payload.Contains(versionId.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessErrorException.Invalid("agent_command_invalid", "命令与插件版本不匹配。");
        }

        var version = await db.GatewayPluginPackVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("插件版本");

        if (version.ArchiveCiphertext is not { Length: > 0 })
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_missing", "该版本没有二进制归档。");
        }

        var archive = protector.UnprotectPluginArchive(version.ArchiveCiphertext);
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(archive))
            .ToLowerInvariant();

        if (!string.Equals(actual, version.ArchiveSha256, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_corrupt", "插件归档校验失败。");
        }

        return (archive, $"plugin-{version.Version}.tar.gz");
    }

    private async Task<GatewayAgentCommand?> TryClaimAsync(
        GatewayAgent agent,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var now = clock.UtcNow;
        var command = await db.GatewayAgentCommands
            .FromSqlInterpolated($"""
                SELECT * FROM gateway.agent_commands
                WHERE agent_id = {agent.Id} AND status = 'queued'
                ORDER BY created_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .FirstOrDefaultAsync(cancellationToken);

        if (command is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        command.Status = AgentCommandStatuses.Claimed;
        command.ClaimedAt = now;
        command.LeaseUntil = now.AddSeconds(options.Value.CommandTimeoutSeconds);
        command.Attempts += 1;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return command;
    }

    private AgentCommandEnvelope ToEnvelope(GatewayAgentCommand command)
    {
        using var payload = JsonDocument.Parse(command.Payload);

        return new AgentCommandEnvelope(
            command.Id,
            command.Kind,
            command.CreatedAt,
            command.LeaseUntil ?? clock.UtcNow.AddSeconds(options.Value.CommandTimeoutSeconds),
            payload.RootElement.Clone());
    }

    private static string? TrimError(string? value, bool succeeded)
        => succeeded ? null : Trim(value ?? "代理执行失败。", 2000);
}
