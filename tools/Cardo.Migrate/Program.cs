using System.Security.Cryptography;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

var arguments = ParseArguments(args);

var connectionString = Require("--connection");
var legacyKeys = new DirectoryInfo(Require("--legacy-keys"));
var keys = new DirectoryInfo(Require("--keys"));
var legacyAppName = arguments.GetValueOrDefault("--legacy-app-name", "mc609");

if (!legacyKeys.Exists)
{
    throw new DirectoryNotFoundException($"旧密钥环不存在：{legacyKeys.FullName}");
}

var legacyServices = new ServiceCollection();
legacyServices
    .AddDataProtection()
    .SetApplicationName(legacyAppName)
    .PersistKeysToFileSystem(legacyKeys);
await using var legacyServiceProvider = legacyServices.BuildServiceProvider();
var legacyProvider = legacyServiceProvider.GetRequiredService<IDataProtectionProvider>();

// 目标密钥环可能已由证书保护；与 Host 使用同一证书才能写入新密文。
var currentServices = new ServiceCollection();
currentServices.AddCardoDataProtection(new DataProtectionSettings(
    keys.FullName,
    Environment.GetEnvironmentVariable("DataProtection__CertificatePath"),
    Environment.GetEnvironmentVariable("DataProtection__CertificatePassword"),
    RequireCertificate: false));
await using var currentServiceProvider = currentServices.BuildServiceProvider();
var currentProvider = currentServiceProvider.GetRequiredService<IDataProtectionProvider>();

// 旧用途名来自 legacy-yarp-console 基线，只允许出现在迁移工具中。
var legacySigning = legacyProvider.CreateProtector("mc609.oidc.signing-key.v1");
var currentSigning = currentProvider.CreateProtector(SigningKeyProtector.ProtectorPurpose);
var legacyTotp = legacyProvider.CreateProtector("mc609.totp.v1");
var currentTotp = currentProvider.CreateProtector(TotpSecretProtector.ProtectorPurpose);

await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();
await using var transaction = await connection.BeginTransactionAsync();

var signingKeys = await LoadAsync(
    connection,
    transaction,
    "select id, private_key_protected from oidc.signing_keys order by created_at");

var reprotectedKeys = 0;
foreach (var (id, value) in signingKeys)
{
    var plain = Unprotect(legacySigning, value, $"签名密钥 {id}");
    var protectedValue = currentSigning.Protect(plain);
    Verify(currentSigning, protectedValue, plain, $"签名密钥 {id}");

    await using var update = new NpgsqlCommand(
        "update oidc.signing_keys set private_key_protected = @value where id = @id",
        connection,
        transaction);
    update.Parameters.AddWithValue("value", protectedValue);
    update.Parameters.AddWithValue("id", id);
    await update.ExecuteNonQueryAsync();
    reprotectedKeys++;
}

var totpCredentials = await LoadAsync(
    connection,
    transaction,
    "select id, secret from identity.credentials where type = 'totp' order by created_at");

var reprotectedTotp = 0;
foreach (var (id, value) in totpCredentials)
{
    var plain = Unprotect(legacyTotp, value, $"TOTP 凭据 {id}");
    var protectedValue = currentTotp.Protect(plain);
    Verify(currentTotp, protectedValue, plain, $"TOTP 凭据 {id}");

    await using var update = new NpgsqlCommand(
        "update identity.credentials set secret = @value where id = @id",
        connection,
        transaction);
    update.Parameters.AddWithValue("value", protectedValue);
    update.Parameters.AddWithValue("id", id);
    await update.ExecuteNonQueryAsync();
    reprotectedTotp++;
}

await transaction.CommitAsync();

Console.WriteLine($"签名密钥重新保护：{reprotectedKeys}");
Console.WriteLine($"TOTP 凭据重新保护：{reprotectedTotp}");
Console.WriteLine("密钥迁移完成。");

static async Task<List<(Guid Id, string Value)>> LoadAsync(
    NpgsqlConnection connection,
    NpgsqlTransaction transaction,
    string sql)
{
    var rows = new List<(Guid, string)>();

    await using var command = new NpgsqlCommand(sql, connection, transaction);
    await using var reader = await command.ExecuteReaderAsync();

    while (await reader.ReadAsync())
    {
        rows.Add((reader.GetGuid(0), reader.GetString(1)));
    }

    return rows;
}

static string Unprotect(IDataProtector protector, string value, string subject)
{
    try
    {
        return protector.Unprotect(value);
    }
    catch (CryptographicException ex)
    {
        throw new InvalidOperationException(
            $"{subject} 无法用旧密钥环解密。请确认 --legacy-keys 指向旧 Host 的 DataProtection 目录。",
            ex);
    }
}

static void Verify(IDataProtector protector, string protectedValue, string expected, string subject)
{
    if (!string.Equals(protector.Unprotect(protectedValue), expected, StringComparison.Ordinal))
    {
        throw new InvalidOperationException($"{subject} 重新保护后校验失败。");
    }
}

static Dictionary<string, string> ParseArguments(string[] values)
{
    var result = new Dictionary<string, string>(StringComparer.Ordinal);

    for (var index = 0; index < values.Length; index += 2)
    {
        if (index + 1 >= values.Length || !values[index].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"无法解析参数：{values[index]}。用法：--connection ... --legacy-keys ... --keys ...");
        }

        result[values[index]] = values[index + 1];
    }

    return result;
}

string Require(string key)
    => arguments.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
        ? value
        : throw new ArgumentException($"缺少参数 {key}。");
