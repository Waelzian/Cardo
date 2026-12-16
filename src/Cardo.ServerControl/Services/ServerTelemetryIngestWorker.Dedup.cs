using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerTelemetryIngestWorker
{
    private static List<(Guid ServerId, ServerMetricReport Sample)> Flatten(
        IReadOnlyList<ServerTelemetrySampleBatch> batches)
        => batches
            .SelectMany(batch => batch.Samples.Select(sample => (batch.ServerId, Sample: sample)))
            .ToList();

    private List<(Guid ServerId, ServerMetricReport Sample)> FilterNewSamples(
        IReadOnlyList<(Guid ServerId, ServerMetricReport Sample)> samples)
    {
        PruneRecentSamples();

        var result = new List<(Guid ServerId, ServerMetricReport Sample)>(samples.Count);
        var seen = new HashSet<(Guid ServerId, DateTime SampledAt)>();

        foreach (var item in samples)
        {
            var key = (item.ServerId, item.Sample.SampledAt);
            if (!_recentSamples.ContainsKey(key) && seen.Add(key))
            {
                result.Add(item);
            }
        }

        return result;
    }

    private void MarkInserted(IReadOnlyList<(Guid ServerId, ServerMetricReport Sample)> samples)
    {
        var now = DateTime.UtcNow;
        foreach (var item in samples)
        {
            _recentSamples[(item.ServerId, item.Sample.SampledAt)] = now;
        }
    }

    private void PruneRecentSamples()
    {
        var now = DateTime.UtcNow;
        if (now - _lastSamplePrune < TimeSpan.FromMinutes(1))
        {
            return;
        }

        _lastSamplePrune = now;
        if (_recentSamples.Count > MaxRecentSamples)
        {
            _recentSamples.Clear();
            return;
        }

        var cutoff = now - RecentSampleRetention;
        foreach (var key in _recentSamples
                     .Where(pair => pair.Value < cutoff)
                     .Select(pair => pair.Key)
                     .ToList())
        {
            _recentSamples.Remove(key);
        }
    }
}
