using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

var builder = WebApplication.CreateBuilder(args);
var zones = (Environment.GetEnvironmentVariable("DNS_MOCK_ZONES") ?? "example.test")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var challtestsrv = Environment.GetEnvironmentVariable("DNS_MOCK_CHALLTESTSRV");
var http = new HttpClient { BaseAddress = new Uri(challtestsrv ?? "http://challtestsrv:8055") };
var records = new RecordStore();

var app = builder.Build();

// ---------------- Cloudflare v4 ----------------
app.MapGet("/client/v4/zones", (HttpRequest request) =>
{
    var name = request.Query["name"].ToString();
    var result = zones
        .Where(zone => name.Length == 0 || zone.Equals(name, StringComparison.OrdinalIgnoreCase))
        .Select(zone => new { id = zone, name = zone, status = "active" })
        .ToArray();

    return Results.Json(new { success = true, result });
});

app.MapGet("/client/v4/zones/{zoneId}/dns_records", (string zoneId, HttpRequest request) =>
{
    var name = request.Query["name"].ToString();
    var result = records.List(zoneId)
        .Where(record => name.Length == 0 || record.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        .Select(record => new
        {
            id = record.Id,
            name = record.Name,
            content = record.Value,
            type = "TXT",
            ttl = 60,
        })
        .ToArray();

    return Results.Json(new { success = true, result });
});

app.MapPost("/client/v4/zones/{zoneId}/dns_records", async (string zoneId, JsonObject body) =>
{
    var name = body["name"]?.GetValue<string>() ?? string.Empty;
    var value = body["content"]?.GetValue<string>() ?? string.Empty;
    var record = records.Add(zoneId, name, value);
    await SyncAsync(zoneId, name);
    return Results.Json(new
    {
        success = true,
        result = new { id = record.Id, name = record.Name, content = record.Value, type = "TXT", ttl = 60 },
    });
});

app.MapDelete("/client/v4/zones/{zoneId}/dns_records/{recordId}", async (string zoneId, string recordId) =>
{
    var removed = records.Remove(recordId);
    if (removed is not null)
    {
        await SyncAsync(zoneId, removed.Name);
    }

    return Results.Json(new { success = true, result = new { id = recordId } });
});

// ---------------- Aliyun Alidns RPC ----------------
app.MapMethods("/", ["GET", "POST"], async (HttpRequest request) =>
{
    var action = request.Query["Action"].ToString();
    var form = request.HasFormContentType ? await request.ReadFormAsync() : null;
    string Value(string key) => form?[key].ToString() ?? request.Query[key].ToString();

    return action switch
    {
        "DescribeDomains" => Results.Json(new
        {
            RequestId = Guid.NewGuid().ToString("N"),
            TotalCount = zones.Length,
            PageNumber = 1,
            PageSize = zones.Length,
            Domains = new { Domain = zones.Select(zone => new { DomainName = zone, DomainId = zone }).ToArray() },
        }),
        "DescribeDomainRecords" => DescribeRecords(Value("DomainName"), Value("RRKeyWord")),
        "AddDomainRecord" => AddRecord(
            Value("DomainName"),
            Value("RR"),
            Value("Value"),
            Value("TTL")),
        "DeleteDomainRecord" => DeleteRecord(Value("RecordId")),
        _ => Results.Json(new { RequestId = Guid.NewGuid().ToString("N"), Message = "Unsupported action." }, statusCode: 400),
    };
});

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.Run();

IResult DescribeRecords(string domain, string rr)
{
    var zone = zones.FirstOrDefault(x => x.Equals(domain, StringComparison.OrdinalIgnoreCase)) ?? domain;
    var list = records.List(zone)
        .Where(record => rr.Length == 0 || record.Relative.Equals(rr, StringComparison.OrdinalIgnoreCase))
        .Select(record => new
        {
            RecordId = record.Id,
            DomainName = zone,
            RR = record.Relative,
            Type = "TXT",
            Value = record.Value,
            TTL = 60,
            Status = "ENABLE",
        })
        .ToArray();

    return Results.Json(new
    {
        RequestId = Guid.NewGuid().ToString("N"),
        TotalCount = list.Length,
        PageNumber = 1,
        PageSize = list.Length,
        DomainRecords = new { Record = list },
    });
}

IResult AddRecord(string domain, string rr, string value, string ttl)
{
    var zone = zones.FirstOrDefault(x => x.Equals(domain, StringComparison.OrdinalIgnoreCase)) ?? domain;
    var record = records.Add(zone, $"{rr}.{zone}".TrimStart('.'), value);
    _ = SyncAsync(zone, record.Name);

    return Results.Json(new
    {
        RequestId = Guid.NewGuid().ToString("N"),
        RecordId = record.Id,
    });
}

IResult DeleteRecord(string recordId)
{
    var removed = records.Remove(recordId);
    if (removed is not null)
    {
        _ = SyncAsync(removed.Zone, removed.Name);
    }

    return Results.Json(new { RequestId = Guid.NewGuid().ToString("N") });
}

async Task SyncAsync(string zone, string name)
{
    if (challtestsrv is null)
    {
        return;
    }

    var host = name.EndsWith('.') ? name : name + ".";
    var values = records.List(zone)
        .Where(record => record.Name.Equals(name.TrimEnd('.'), StringComparison.OrdinalIgnoreCase))
        .Select(record => record.Value)
        .ToArray();

    await http.PostAsJsonAsync("/clear-txt", new { host });

    foreach (var value in values)
    {
        await http.PostAsJsonAsync("/set-txt", new { host, value });
    }
}

sealed class RecordStore
{
    private readonly ConcurrentDictionary<string, Record> _records = new(StringComparer.Ordinal);

    public Record Add(string zone, string name, string value)
    {
        var record = new Record(Guid.NewGuid().ToString("N"), zone, name.TrimEnd('.'), value);
        _records[record.Id] = record;
        return record;
    }

    public Record? Remove(string id)
    {
        _records.TryRemove(id, out var record);
        return record;
    }

    public IReadOnlyList<Record> List(string zone)
        => _records.Values
            .Where(record => record.Zone.Equals(zone, StringComparison.OrdinalIgnoreCase))
            .OrderBy(record => record.Id)
            .ToList();
}

sealed record Record(string Id, string Zone, string Name, string Value)
{
    public string Relative
    {
        get
        {
            var suffix = "." + Zone;
            return Name.Length > suffix.Length && Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                ? Name[..^suffix.Length]
                : Name.Equals(Zone, StringComparison.OrdinalIgnoreCase) ? "@" : Name;
        }
    }
}
