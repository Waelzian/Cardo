using System;
using System.Net.Http;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Endpoints;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Security;
using Cardo.ServerControl.Services;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cardo.ServerControl;

/// <summary>
/// 服务器管理面：清单、入网与证书、遥测、会话控制、终端与文件。
/// 认证方案与 gRPC 映射在 Host 装配，本模块只注册业务服务与端点。
/// </summary>
public static class ServerControlModule
{
    public static IServiceCollection AddServerControl(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<ServerOptions>(configuration.GetSection(ServerOptions.SectionName));
        services.Configure<ServerRecordingOptions>(
            configuration.GetSection(ServerRecordingOptions.SectionName));
        services.Configure<ServerRetentionOptions>(
            configuration.GetSection(ServerRetentionOptions.SectionName));
        services.Configure<ServerTelemetryOptions>(
            configuration.GetSection(ServerTelemetryOptions.SectionName));
        services.AddHttpClient(
            ServerMetricObserverStore.HttpClientName,
            client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddSingleton<ServerMetricObserverStore>();
        services.AddSingleton<ServerTelemetryIngestQueue>();
        services.AddSingleton<ServerAgentStateBuffer>();
        services.AddSingleton<ServerMetricRateBaselineStore>();
        services.AddScoped<PostgresServerMetricReader>();
        services.AddScoped<ObserverServerMetricReader>();
        services.AddScoped<IServerMetricReader, ServerMetricReaderRouter>();

        services.AddScoped<ServerAgentRuntimeStore>();
        services.AddScoped<ServerInventoryStore>();
        services.AddScoped<NodePlacementStore>();
        services.AddScoped<INodeDirectory, NodeDirectory>();
        services.AddScoped<INodeAgentGateway, NodeAgentGateway>();
        services.AddScoped<ServerAgentCertificateService>();
        services.AddScoped<ServerManagementService>();
        services.AddScoped<NodeGrantService>();
        services.AddScoped<ServerEnrollmentService>();
        services.AddScoped<ServerTelemetryService>();
        services.AddScoped<ServerInventoryService>();
        services.TryAddScoped<IApprovalPeerDirectory, StrictApprovalPeerDirectory>();
        services.AddScoped<ServerCommandService>();
        services.AddScoped<ServerTaskService>();
        services.AddScoped<ServerTaskRetryService>();
        services.AddScoped<AlertRuleService>();
        services.AddScoped<AlertEventStore>();
        services.AddScoped<AlertNotificationService>();
        services.AddSingleton<AlertNotificationQueue>();
        services.AddHttpClient<AlertWebhookClient>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
            });
        services.AddScoped<ServerLedgerCleanupService>();
        services.AddScoped<ServerCommandDispatcher>();
        services.AddScoped<ServerContainerLogService>();
        services.AddScoped<ServerFileService>();
        services.AddScoped<ServerFileExtendedService>();
        services.AddScoped<ServerFileUploadService>();
        services.AddScoped<ServerFileEditService>();
        services.AddScoped<ServerHostInspectionService>();
        services.AddScoped<ServerLogStreamService>();
        services.AddScoped<ServerCronService>();
        services.AddScoped<ServerContainerWorkspaceService>();
        services.AddScoped<Cardo.Shared.IGatewaySidecarLauncher, ServerGatewaySidecarLauncher>();
        services.AddScoped<ServerContainerAuditFilter>();
        services.AddScoped<ServerCommandTemplateService>();
        services.AddScoped<AgentReleaseService>();
        services.AddScoped<AgentUpdateKeyService>();
        services.AddScoped<AgentUpdateTokenService>();
        services.AddScoped<AgentUpdateService>();
        services.AddScoped<ServerFileDownloadService>();
        services.AddScoped<TerminalSessionService>();
        services.AddScoped<AgentSessionDispatcher>();
        services.AddScoped<IServerOverviewProvider, ServerOverviewProvider>();
        services.AddScoped<Grpc.AgentControlGrpcService>();

        services.AddSingleton<ServerAgentSessionHub>();
        services.AddSingleton<ServerAgentPresenceBuffer>();
        services.AddSingleton<ServerAgentCapabilityBuffer>();
        services.AddSingleton<ServerTelemetryWatchService>();
        services.AddSingleton<ServerAgentCertificateValidationCache>();
        services.AddSingleton<ServerConcurrencyLimiter>();
        services.AddSingleton<TerminalSessionTracker>();
        services.AddSingleton<ServerLiveTelemetryBuffer>();
        services.AddSingleton<TerminalTicketStore>();
        services.AddSingleton<TerminalRecordingService>();
        services.AddSingleton<TerminalSocketBridge>();

        services.AddHostedService<ServerAgentPresenceWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<ServerTelemetryWatchService>());
        services.AddHostedService<ServerOpsReconciliationService>();
        services.AddHostedService<ServerCommandPumpService>();
        services.AddHostedService<ServerTelemetryIngestWorker>();
        services.AddHostedService<AlertEvaluationService>();
        services.AddHostedService<AlertNotificationWorker>();
        services.AddHostedService<AgentUpdateCoordinator>();
        services.AddHostedService<ServerRetentionService>();
        services.AddHostedService<ServerMetricRollupService>();
        services.AddHostedService<ServerMetricPartitionService>();

        return services;
    }

    public static IEndpointRouteBuilder MapServerControlEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapServerEndpoints();
        app.MapNodeGrantEndpoints();
        app.MapServerAgentEnrollEndpoints();
        app.MapServerOpsEndpoints();
        app.MapServerTaskEndpoints();
        app.MapAlertEndpoints();
        app.MapAgentUpdateEndpoints();
        app.MapServerFileEndpoints();
        app.MapServerFileBatchEndpoints();
        app.MapServerTerminalEndpoints();
        app.MapServerHostEndpoints();
        app.MapServerContainerEndpoints();
        app.MapServerTemplateEndpoints();
        return app;
    }
}
