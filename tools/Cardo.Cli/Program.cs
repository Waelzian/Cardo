using Cardo.Cli;
using Cardo.Data;
using Cardo.Identity;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

try
{
    var options = CliOptions.Parse(args);
    var connectionString = options.Get("connection")
                           ?? Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                           ?? "Host=localhost;Port=5432;Database=cardo;Username=cardo";

    Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

    await using var provider = BuildServices(connectionString);
    await using var scope = provider.CreateAsyncScope();

    return options switch
    {
        { Group: "admin", Command: "reset-mfa" } =>
            await CliCommands.ResetMfaAsync(scope.ServiceProvider, options),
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

static ServiceProvider BuildServices(string connectionString)
{
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddMemoryCache();
    services.AddHttpContextAccessor();
    services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
    services.AddDbContext<CardoDbContext>((provider, options) =>
    {
        options.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>());
        options.UseSnakeCaseNamingConvention();
    });
    services.AddSingleton<IClock, SystemClock>();
    services.AddDataProtection().SetApplicationName("cardo-cli");
    services.AddPlatform();
    services.AddIdentity();
    return services.BuildServiceProvider();
}
