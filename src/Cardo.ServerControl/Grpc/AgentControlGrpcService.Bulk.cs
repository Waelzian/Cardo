using Cardo.Agent.V1;
using Cardo.ServerControl.Services;
using Cardo.Shared.Abstractions;
using Grpc.Core;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Grpc;

public sealed partial class AgentControlGrpcService
{
    /// <summary>
    /// 数据面通道：HELLO 校验通过后挂到当前控制会话。控制连接断开时由 Hub 一并失败。
    /// </summary>
    public override async Task BulkSession(
        IAsyncStreamReader<BulkFrame> requestStream,
        IServerStreamWriter<BulkFrame> responseStream,
        ServerCallContext context)
    {
        var serverId = ResolveServerId(context, string.Empty);

        if (!await requestStream.MoveNext(context.CancellationToken))
        {
            return;
        }

        var hello = requestStream.Current;
        if (hello.Kind != BulkFrame.Types.Kind.Hello || hello.ProtocolVersion < 2)
        {
            await responseStream.WriteAsync(new BulkFrame
            {
                Kind = BulkFrame.Types.Kind.Error,
                ErrorCode = "unsupported_version",
                ErrorMessage = "代理数据通道协议版本过低。",
            });

            return;
        }

        AgentConnection control;

        try
        {
            control = hub.Require(serverId);
        }
        catch (BusinessErrorException ex)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, ex.Message));
        }

        var bulk = hub.RegisterBulk(serverId, control);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        bulk.RequestAbort = linked.Cancel;

        var pump = Task.Run(
            () => PumpBulkOutboundAsync(bulk, responseStream, linked),
            CancellationToken.None);

        try
        {
            await bulk.DispatchAsync(hello, linked.Token);

            await foreach (var frame in requestStream.ReadAllAsync(linked.Token))
            {
                try
                {
                    await bulk.DispatchAsync(frame, linked.Token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "处理服务器 {ServerId} 的 bulk 帧失败。", serverId);
                }
            }
        }
        catch (Exception ex) when (ex is RpcException or OperationCanceledException or IOException)
        {
            // 客户端断线或流被取消，统一走 finally 清理。
        }
        finally
        {
            bulk.RequestAbort = null;
            linked.Cancel();
            hub.UnregisterBulk(bulk);
        }

        await pump;
    }

    private static async Task PumpBulkOutboundAsync(
        AgentBulkConnection bulk,
        IServerStreamWriter<BulkFrame> writer,
        CancellationTokenSource linked)
    {
        try
        {
            await foreach (var frame in bulk.Outbound.ReadAllAsync(linked.Token))
            {
                await writer.WriteAsync(frame, linked.Token);
            }
        }
        catch (Exception ex) when (ex is RpcException or OperationCanceledException or IOException)
        {
            // 写端失败时主动取消读取端，避免半开连接。
        }
        finally
        {
            linked.Cancel();
        }
    }
}
