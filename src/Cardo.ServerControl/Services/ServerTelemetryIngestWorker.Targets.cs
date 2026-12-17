using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerTelemetryIngestWorker
{
    private Task WriteObserverAsync(
        IReadOnlyList<ServerTelemetrySampleBatch> batches,
        ServerTelemetryOptions current,
        CancellationToken cancellationToken)
    {
        var maxRows = Math.Clamp(current.Ingest.MaxRowsPerInsert, 100, 2000);
        return WriteBatchedTargetAsync(
            batches,
            "observer",
            maxRows,
            (chunk, _, ct) => observerStore.InsertSamplesAsync(chunk, ct),
            cancellationToken);
    }

    private async Task WriteBatchedTargetAsync(
        IReadOnlyList<ServerTelemetrySampleBatch> batches,
        string storeName,
        int maxRows,
        Func<List<(Guid ServerId, ServerMetricReport Sample)>, int, CancellationToken, Task> writer,
        CancellationToken cancellationToken)
    {
        var samples = Flatten(batches);
        var fresh = FilterNewSamples(samples);

        for (var offset = 0; offset < fresh.Count; offset += maxRows)
        {
            var chunk = fresh.Skip(offset).Take(maxRows).ToList();
            await writer(chunk, offset, cancellationToken);
            MarkInserted(chunk);
        }

        if (fresh.Count > 0)
        {
            metrics.Add(
                "cardo_server_telemetry_samples_written_total",
                "Telemetry samples written.",
                "counter",
                fresh.Count,
                ("store", storeName));
        }

        if (samples.Count > fresh.Count)
        {
            metrics.Add(
                "cardo_server_telemetry_samples_deduplicated_total",
                "Telemetry samples skipped as replayed duplicates.",
                "counter",
                samples.Count - fresh.Count,
                ("store", storeName));
        }
    }
}
