using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

return args.Length == 0 ? Usage() : args[0] switch
{
    "keygen" => Keygen(args.Skip(1).ToArray()),
    "pack" => Pack(args.Skip(1).ToArray()),
    "sign" => Sign(args.Skip(1).ToArray()),
    "verify" => Verify(args.Skip(1).ToArray()),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("""
        Cardo 插件包工具：
          keygen --private <path> --public <path>
          pack --dir <plugin-dir> --out <archive.tar.gz>
          sign --in <archive.tar.gz> --out <signed.tar.gz> --key <base64-seed> --key-id <id>
          verify --in <archive.tar.gz> --public <base64-public-key>
        """);
    return 1;
}

static int Keygen(string[] args)
{
    var options = Parse(args);
    var privatePath = Require(options, "private");
    var publicPath = Require(options, "public");

    var random = new Org.BouncyCastle.Security.SecureRandom();
    var generator = new Org.BouncyCastle.Crypto.Generators.Ed25519KeyPairGenerator();
    generator.Init(new Ed25519KeyGenerationParameters(random));
    var pair = generator.GenerateKeyPair();
    var privateKey = (Ed25519PrivateKeyParameters)pair.Private;
    var publicKey = (Ed25519PublicKeyParameters)pair.Public;

    File.WriteAllText(privatePath, Convert.ToBase64String(privateKey.GetEncoded()));
    File.WriteAllText(publicPath, Convert.ToBase64String(publicKey.GetEncoded()));
    Console.WriteLine($"private: {privatePath}");
    Console.WriteLine($"public:  {File.ReadAllText(publicPath).Trim()}");
    return 0;
}

static int Pack(string[] args)
{
    var options = Parse(args);
    var dir = Require(options, "dir");
    var output = Require(options, "out");
    var manifestPath = Path.Combine(dir, "manifest.json");
    var manifest = JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject
                   ?? throw new InvalidOperationException("manifest.json 必须是 JSON 对象。");

    var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
    foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(dir, path).Replace('\\', '/');
        if (relative is "manifest.json" or "README.md" or "README.txt")
        {
            continue;
        }
        files[relative] = File.ReadAllBytes(path);
    }

    var fileList = new JsonArray();
    foreach (var (path, content) in files)
    {
        fileList.Add(new JsonObject
        {
            ["path"] = path,
            ["sha256"] = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(),
        });
    }

    manifest["files"] = fileList;
    manifest.Remove("signature");
    WriteArchive(output, manifest, files);
    Console.WriteLine($"archive: {output}");
    return 0;
}

static int Sign(string[] args)
{
    var options = Parse(args);
    var input = Require(options, "in");
    var output = Require(options, "out");
    var keyId = Require(options, "key-id");
    var seed = Convert.FromBase64String(Require(options, "key"));

    var (manifest, files) = ReadArchive(input);
    var signature = SignPayload(BuildPayload(manifest), new Ed25519PrivateKeyParameters(seed, 0));
    manifest["signature"] = new JsonObject
    {
        ["algorithm"] = "ed25519",
        ["keyId"] = keyId,
        ["value"] = Convert.ToBase64String(signature),
    };

    WriteArchive(output, manifest, files);
    Console.WriteLine($"signed: {output}");
    return 0;
}

static int Verify(string[] args)
{
    var options = Parse(args);
    var input = Require(options, "in");
    var publicKey = Convert.FromBase64String(Require(options, "public"));
    var (manifest, _) = ReadArchive(input);
    var signature = manifest["signature"] as JsonObject
                    ?? throw new InvalidOperationException("manifest 缺少 signature。");
    var value = Convert.FromBase64String(signature["value"]?.GetValue<string>() ?? "");

    var verifier = new Ed25519Signer();
    verifier.Init(false, new Ed25519PublicKeyParameters(publicKey, 0));
    var payload = Encoding.UTF8.GetBytes(BuildPayload(manifest));
    verifier.BlockUpdate(payload, 0, payload.Length);

    if (!verifier.VerifySignature(value))
    {
        Console.Error.WriteLine("签名无效。");
        return 2;
    }

    Console.WriteLine("签名有效。");
    return 0;
}

static byte[] SignPayload(string payload, Ed25519PrivateKeyParameters key)
{
    var signer = new Ed25519Signer();
    signer.Init(true, key);
    var bytes = Encoding.UTF8.GetBytes(payload);
    signer.BlockUpdate(bytes, 0, bytes.Length);
    return signer.GenerateSignature();
}

static string BuildPayload(JsonObject manifest)
{
    var name = manifest["name"]?.GetValue<string>() ?? "";
    var version = manifest["version"]?.GetValue<string>() ?? "";
    var range = manifest["apisixVersionRange"]?.GetValue<string>() ?? "";
    var files = (manifest["files"] as JsonArray ?? [])
        .Select(x => x as JsonObject)
        .Where(x => x is not null)
        .Select(x => new
        {
            Path = x!["path"]?.GetValue<string>() ?? "",
            Sha256 = x!["sha256"]?.GetValue<string>() ?? "",
        })
        .Where(x => x.Path.Length > 0)
        .OrderBy(x => x.Path, StringComparer.Ordinal);

    var builder = new StringBuilder();
    builder.Append("cardo-plugin-pack-v1\n");
    builder.Append("name=").Append(name).Append('\n');
    builder.Append("version=").Append(version).Append('\n');
    builder.Append("apisixVersionRange=").Append(range).Append('\n');
    builder.Append("files:\n");
    foreach (var file in files)
    {
        builder.Append(file.Path).Append('=').Append(file.Sha256).Append('\n');
    }
    return builder.ToString();
}

static void WriteArchive(string path, JsonObject manifest, IReadOnlyDictionary<string, byte[]> files)
{
    using var file = File.Create(path);
    using var gzip = new GZipStream(file, CompressionLevel.SmallestSize);
    using var tar = new TarWriter(gzip, TarEntryFormat.Pax);

    WriteEntry(tar, "manifest.json", Encoding.UTF8.GetBytes(manifest.ToJsonString()));
    foreach (var (name, content) in files)
    {
        WriteEntry(tar, name, content);
    }
}

static void WriteEntry(TarWriter tar, string path, byte[] content)
{
    tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path)
    {
        DataStream = new MemoryStream(content, writable: false),
    });
}

static (JsonObject Manifest, SortedDictionary<string, byte[]> Files) ReadArchive(string path)
{
    using var file = File.OpenRead(path);
    using var gzip = new GZipStream(file, CompressionMode.Decompress);
    using var tar = new TarReader(gzip);

    JsonObject? manifest = null;
    var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);

    TarEntry? entry;
    while ((entry = tar.GetNextEntry()) is not null)
    {
        if (entry.DataStream is null)
        {
            continue;
        }
        using var buffer = new MemoryStream();
        entry.DataStream.CopyTo(buffer);
        if (entry.Name == "manifest.json")
        {
            manifest = JsonNode.Parse(buffer.ToArray()) as JsonObject
                       ?? throw new InvalidOperationException("manifest.json 不合法。");
        }
        else
        {
            files[entry.Name] = buffer.ToArray();
        }
    }

    return (manifest ?? throw new InvalidOperationException("缺少 manifest.json。"), files);
}

static Dictionary<string, string> Parse(string[] args)
{
    var result = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 0; i < args.Length - 1; i += 2)
    {
        if (args[i].StartsWith("--", StringComparison.Ordinal))
        {
            result[args[i][2..]] = args[i + 1];
        }
    }
    return result;
}

static string Require(Dictionary<string, string> options, string name)
    => options.TryGetValue(name, out var value) && value.Length > 0
        ? value
        : throw new InvalidOperationException($"缺少 --{name}。");
