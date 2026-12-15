using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 插件安装/四层监听命令的超时与收尾：租约过期的命令重排或失败；
/// 所有代理回报后由安装服务做 APISIX 运行时验证与补偿。
/// </summary>
public sealed class PluginInstallationWorker(
    IServiceScopeFactory scopeFactory,
    Services.GatewayAgentSessionHub sessions,
    ILogger<PluginInstallationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
                var installations = scope.ServiceProvider.GetRequiredService<Services.PluginInstallationService>();
                var profiles = scope.ServiceProvider.GetRequiredService<Services.StreamProfileService>();
                var clock = scope.ServiceProvider.GetRequiredService<IClock>();
                var agentOptions = scope.ServiceProvider.GetRequiredService<IOptions<GatewayAgentOptions>>().Value;
                var now = clock.UtcNow;

                var expired = await db.GatewayAgentCommands
                    .Where(x => x.Status == AgentCommandStatuses.Claimed && x.LeaseUntil < now)
                    .ToListAsync(stoppingToken);

                foreach (var command in expired)
                {
                    sessions.TryCancel(command.AgentId, command.Id, "lease_expired");

                    if (command.Attempts >= 2)
                    {
                        command.Status = AgentCommandStatuses.TimedOut;
                        command.Error = "代理执行超时。";
                        command.FinishedAt = now;
                    }
                    else
                    {
                        command.Status = AgentCommandStatuses.Queued;
                        command.LeaseUntil = null;
                        command.ClaimedAt = null;
                    }
                }

                if (expired.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                }

                var running = await db.GatewayPluginInstallations
                    .Where(x => x.Status == PluginInstallationStatuses.Running)
                    .ToListAsync(stoppingToken);

                foreach (var installation in running)
                {
                    try
                    {
                        var commands = await db.GatewayAgentCommands
                            .Where(x => x.InstallationId == installation.Id)
                            .ToListAsync(stoppingToken);

                        if (installation.RequestedAt < now.AddSeconds(-agentOptions.CommandTimeoutSeconds * 3)
                            && commands.Any(x => !AgentCommandStatuses.IsTerminal(x.Status)))
                        {
                            foreach (var command in commands.Where(x => !AgentCommandStatuses.IsTerminal(x.Status)))
                            {
                                command.Status = AgentCommandStatuses.TimedOut;
                                command.Error = "安装操作整体超时。";
                                command.FinishedAt = now;
                            }
                            await db.SaveChangesAsync(stoppingToken);
                            await installations.FinalizeAsync(installation, stoppingToken);
                            continue;
                        }

                        if (commands.Count == 0)
                        {
                            installation.Status = PluginInstallationStatuses.Failed;
                            installation.Error = "没有代理命令。";
                            installation.FinishedAt = now;
                            await db.SaveChangesAsync(stoppingToken);
                            continue;
                        }

                        if (commands.All(x => AgentCommandStatuses.IsTerminal(x.Status)))
                        {
                            await installations.FinalizeAsync(installation, stoppingToken);
                        }
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // 单个安装失败不能中断同一轮的其余安装。
                        logger.LogWarning(ex, "收尾插件安装 {InstallationId} 失败，本轮跳过。", installation.Id);
                    }
                }

                var rolling = await db.GatewayPluginInstallations
                    .Where(x => x.Status == PluginInstallationStatuses.RollingBack)
                    .ToListAsync(stoppingToken);

                foreach (var installation in rolling)
                {
                    try
                    {
                        var commands = await db.GatewayAgentCommands
                            .Where(x => x.InstallationId == installation.Id)
                            .ToListAsync(stoppingToken);
                        var rollbacks = commands
                            .Where(x => x.Kind == AgentCommandKinds.PluginRollback)
                            .ToList();

                        if (rollbacks.Count == 0)
                        {
                            // 回滚命令缺失会让安装永久停在 RollingBack，必须终态化。
                            installation.Status = PluginInstallationStatuses.Inconsistent;
                            installation.Error ??= "安装失败且缺少回滚命令，状态未知。";
                            installation.FinishedAt = now;
                            await db.SaveChangesAsync(stoppingToken);
                            continue;
                        }

                        if (rollbacks.Any(x => !AgentCommandStatuses.IsTerminal(x.Status)))
                        {
                            continue;
                        }

                        installation.Status = rollbacks.All(x => x.Status == AgentCommandStatuses.Succeeded)
                            ? PluginInstallationStatuses.Failed
                            : PluginInstallationStatuses.Inconsistent;
                        installation.FinishedAt = now;
                        installation.Error ??= "安装失败，已回滚。";
                        await db.SaveChangesAsync(stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "收尾回滚中的安装 {InstallationId} 失败，本轮跳过。", installation.Id);
                    }
                }

                var profileRows = await db.GatewayStreamProfiles
                    .Where(x => x.Status == StreamProfileStatuses.Applying)
                    .ToListAsync(stoppingToken);

                foreach (var profile in profileRows)
                {
                    try
                    {
                        await profiles.FinalizeApplyAsync(profile, stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "收尾流配置 {DeploymentId} 失败，本轮跳过。", profile.DeploymentId);
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "插件安装后台任务失败。");
            }
        }
    }
}
