using System.Globalization;
using System.Text;
using System.Text.Json;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Stores;

/// <summary>
/// 服务器遥测的 ClickHouse HTTP 访问。写入原始样本，读取历史/最新与告警分钟桶；
/// 容量守卫的 DDL 走独立账号（未配置时回退读写账号，仅本机开发使用）。
/// </summary>
public sealed partial class ServerMetricClickHouseStore(
    IHttpClientFactory httpFactory,
    IOptionsMonitor<ServerTelemetryOptions> options,
    ILogger<ServerMetricClickHouseStore> logger)
{
    public const string HttpClientName = "server-metrics-clickhouse";

    private ServerTelemetryClickHouseOptions ClickHouse => options.CurrentValue.ClickHouse;

    private string Database => string.IsNullOrWhiteSpace(ClickHouse.Database) ? "cardo" : ClickHouse.Database;

    public bool IsConfigured
        => ClickHouse.Enabled
           && !string.IsNullOrWhiteSpace(ClickHouse.Url)
           && !string.IsNullOrWhiteSpace(ClickHouse.Username);

    /// <summary>批量写入 15s 原始样本；物化视图负责聚合分钟桶。</summary>
    public async Task InsertSamplesAsync(
        IReadOnlyList<(Guid ServerId, ServerMetricReport Sample)> samples,
        string? dedupToken,
        CancellationToken cancellationToken)
    {
        if (samples.Count == 0)
        {
            return;
        }

        EnsureConfigured();

        var builder = new StringBuilder(samples.Count * 320);

        foreach (var (serverId, sample) in samples)
        {
            var disks = ServerMetricMapping.ParseDisks(sample.Disks)
                .Select(disk => new object[]
                {
                    disk.Mount,
                    disk.Device,
                    disk.TotalBytes,
                    disk.UsedBytes,
                })
                .ToList();

            builder.Append(JsonSerializer.Serialize(new
            {
                server_id = serverId,
                sampled_at = sample.SampledAt,
                cpu_percent = sample.CpuPercent,
                memory_used_bytes = sample.MemoryUsedBytes,
                memory_total_bytes = sample.MemoryTotalBytes,
                memory_available_bytes = sample.MemoryAvailableBytes,
                swap_used_bytes = sample.SwapUsedBytes,
                load_1m = sample.Load1m,
                load_5m = sample.Load5m,
                load_15m = sample.Load15m,
                net_rx_bytes_sec = sample.NetRxBytesSec,
                net_tx_bytes_sec = sample.NetTxBytesSec,
                net_rx_bytes_total = sample.NetRxBytesTotal,
                net_tx_bytes_total = sample.NetTxBytesTotal,
                disk_io_read_bytes = sample.DiskIoReadBytes,
                disk_io_write_bytes = sample.DiskIoWriteBytes,
                disks,
                disk_max_used_percent = sample.DiskMaxUsedPercent,
                uptime_seconds = sample.UptimeSeconds,
                process_count = sample.ProcessCount,
            })).Append('\n');
        }

        var sql = $"""
            INSERT INTO {Database}.server_metric_samples (
                server_id, sampled_at, cpu_percent, memory_used_bytes, memory_total_bytes,
                memory_available_bytes, swap_used_bytes, load_1m, load_5m, load_15m,
                net_rx_bytes_sec, net_tx_bytes_sec, net_rx_bytes_total, net_tx_bytes_total,
                disk_io_read_bytes, disk_io_write_bytes, disks, disk_max_used_percent,
                uptime_seconds, process_count)
            FORMAT JSONEachRow
            {builder}
            """;

        var parameters = BaseParameters(ClickHouse.InsertTimeoutMs, 2, readOnly: false);
        parameters["date_time_input_format"] = "best_effort";
        parameters["async_insert"] = "0";
        parameters["max_insert_block_size"] = Math.Max(1024, samples.Count).ToString(CultureInfo.InvariantCulture);

        if (!string.IsNullOrWhiteSpace(dedupToken))
        {
            parameters["insert_deduplication_token"] = dedupToken;
        }

        await PostAsync(sql, parameters, useDdlAccount: false, ClickHouse.InsertTimeoutMs, cancellationToken);
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new BusinessErrorException(
                503,
                "telemetry_store_disabled",
                "服务器遥测 ClickHouse 存储未启用。");
        }
    }

    private Dictionary<string, string?> BaseParameters(int timeoutMs, int maxThreads, bool readOnly = true)
        => new()
        {
            ["readonly"] = readOnly ? "1" : "0",
            ["max_execution_time"] = Math.Max(1, timeoutMs / 1000).ToString(CultureInfo.InvariantCulture),
            ["max_threads"] = Math.Max(1, maxThreads).ToString(CultureInfo.InvariantCulture),
            ["max_memory_usage"] = Math.Max(16L * 1024 * 1024, ClickHouse.MaxQueryMemoryBytes)
                .ToString(CultureInfo.InvariantCulture),
            ["output_format_json_quote_64bit_integers"] = "0",
            ["date_time_output_format"] = "iso",
            ["date_time_input_format"] = "best_effort",
        };

    private async Task<string> PostAsync(
        string sql,
        IReadOnlyDictionary<string, string?> parameters,
        bool useDdlAccount,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(ClickHouse.Url.TrimEnd('/'), parameters);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(sql, Encoding.UTF8, "text/plain"),
        };

        var (user, password) = useDdlAccount
            ? (string.IsNullOrWhiteSpace(ClickHouse.DdlUsername) ? ClickHouse.Username : ClickHouse.DdlUsername,
                string.IsNullOrWhiteSpace(ClickHouse.DdlUsername) ? ClickHouse.Password : ClickHouse.DdlPassword)
            : (ClickHouse.Username, ClickHouse.Password);

        if (!string.IsNullOrWhiteSpace(user))
        {
            request.Headers.Add("X-ClickHouse-User", user);
        }

        if (!string.IsNullOrWhiteSpace(password))
        {
            request.Headers.Add("X-ClickHouse-Key", password);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Clamp(timeoutMs, 1_000, 120_000)));

        try
        {
            var http = httpFactory.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "ClickHouse 遥测请求失败：status={Status} bodyLength={BodyLength}",
                    (int)response.StatusCode,
                    body.Length);

                throw new BusinessErrorException(
                    503,
                    "telemetry_store_unavailable",
                    "服务器遥测存储暂时不可用。");
            }

            return body;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(
                503,
                "telemetry_store_timeout",
                "服务器遥测存储请求超时。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(
                503,
                "telemetry_store_unavailable",
                "服务器遥测存储暂时不可用。");
        }
    }

    private static string FormatDateTime(DateTime value)
        => value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
}
