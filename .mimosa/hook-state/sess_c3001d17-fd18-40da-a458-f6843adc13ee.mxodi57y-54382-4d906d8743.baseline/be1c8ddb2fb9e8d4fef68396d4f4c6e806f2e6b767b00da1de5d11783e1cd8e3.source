using Cardo.Platform;
using Cardo.Cli;
using Cardo.Data;
using Cardo.Identity;
using Cardo.Identity.Settings;
using Cardo.Platform.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

try
{
    var options = CliOptions.Parse(args);
    var controlConnection = options.Get("connection")
                            ?? Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                            ?? "Host=localhost;Port=5432;Database=cardo;Username=cardo";
    var idpConnection = Environment.GetEnvironmentVariable("ConnectionStrings__Idp")
                        ?? "Host=localhost;Port=5432;Database=cardo_idp;Username=cardo";

    Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

    await using var provider = BuildServices(controlConnection, idpConnection);
    await using var scope = provider.CreateAsyncScope();

    return options switch
    {
        { Group: "bootstrap", Command: "bootstrap" } =>
            CliBootstrap.Run(options),
        { Group: "doctor", Command: "doctor" } =>
            await CliDoctor.RunAsync(options),
        { Group: "admin", Command: "reset-mfa" } =>
            await CliCommands.ResetMfaAsync(scope.ServiceProvider, options),
        { Group: "admin", Command: "create-user" } =>
            await CliCommands.CreateUserAsync(scope.ServiceProvider, options),
        { Group: "admin", Command: "unlock" } =>
            await CliCommands.UnlockAsync(scope.ServiceProvider, options),
        { Group: "security", Command: "mfa" } =>
            await CliCommands.SecurityMfaAsync(scope.ServiceProvider, options),
        _ => throw new CliUsageException(CliOptions.Usage),
    };
}
catch (CliUsageException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"执行失败：{ex.Message}");
    return 1;
}

static ServiceProvider BuildServices(string controlConnection, string idpConnection)
{
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddMemoryCache();
    services.AddHttpContextAccessor();

    var configuration = new ConfigurationBuilder()
        .AddEnvironmentVariables()
        .Build();
    services.AddSingleton<IConfiguration>(configuration);

    var controlDataSource = NpgsqlDataSource.Create(controlConnection);
    var idpDataSource = NpgsqlDataSource.Create(idpConnection);

    // 未命名 NpgsqlDataSource 归 IdP：Identity 的 Dapper Store 与 DatabaseProbe 默认使用身份库。
    services.AddSingleton(idpDataSource);

    services.AddDbContext<CardoDbContext>((_, options) =>
    {
        options.UseNpgsql(controlDataSource);
        options.UseSnakeCaseNamingConvention();
    });
    services.AddDbContext<IdpDbContext>((_, options) =>
    {
        options.UseNpgsql(idpDataSource);
        options.UseSnakeCaseNamingConvention();
    });

    services.AddSingleton<IClock, Cardo.Shared.Abstractions.SystemClock>();

    var keysPath = Environment.GetEnvironmentVariable("DataProtection__KeysPath")
                   ?? Path.Combine(
                       Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                       "Cardo",
                       "keys");
    services.AddCardoDataProtection(new DataProtectionSettings(
        keysPath,
        Environment.GetEnvironmentVariable("DataProtection__CertificatePath"),
        Environment.GetEnvironmentVariable("DataProtection__CertificatePassword"),
        RequireCertificate: false));

    services.Configure<IdpOptions>(options =>
    {
        options.Issuer = Environment.GetEnvironmentVariable("Idp__Issuer") ?? "http://localhost:5081";
        options.InternalApiToken = Environment.GetEnvironmentVariable("Idp__InternalApiToken") ?? string.Empty;
    });

    services.AddPlatform();
    services.AddIdentity();
    return services.BuildServiceProvider();
}
