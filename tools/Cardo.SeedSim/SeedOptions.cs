internal sealed record SeedOptions(
    string DeploymentName,
    string ConnectionString,
    string KeysPath,
    string Stage)
{
    public static SeedOptions Parse(string[] args)
    {
        var deployment = "开发网关";
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Port=5432;Database=cardo;Username=cardo";
        var keys = Environment.GetEnvironmentVariable("DataProtection__KeysPath");
        if (string.IsNullOrWhiteSpace(keys))
        {
            keys = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Cardo",
                "keys");
        }

        var stage = "dev";

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--deployment" when i + 1 < args.Length:
                    deployment = args[++i];
                    break;
                case "--connection" when i + 1 < args.Length:
                    connection = args[++i];
                    break;
                case "--keys" when i + 1 < args.Length:
                    keys = Path.GetFullPath(args[++i]);
                    break;
                case "--stage" when i + 1 < args.Length:
                    stage = args[++i];
                    break;
                default:
                    throw new ArgumentException($"未知参数：{args[i]}");
            }
        }

        return new SeedOptions(deployment, connection, keys, stage);
    }
}
