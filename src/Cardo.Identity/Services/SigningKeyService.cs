using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cardo.Identity.Services;

/// <summary>
/// ID Token 签名密钥。首次使用时生成 RSA 2048，私钥用 Data Protection 加密；
/// 轮换时旧钥进入 retiring，至少保留 24 小时。
/// </summary>
public sealed class SigningKeyService(
    CardoDbContext db,
    SigningKeyProtector protector,
    IMemoryCache cache,
    IClock clock,
    ILogger<SigningKeyService> logger)
{
    public const string Algorithm = "RS256";
    private const string CacheKey = "cardo.oidc.signing-key:active";
    private static readonly TimeSpan RetireWindow = TimeSpan.FromHours(24);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions JwkJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<SigningKeyMaterial> GetActiveAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out SigningKeyMaterial? cached) && cached is not null)
        {
            return cached;
        }

        await Gate.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(CacheKey, out cached) && cached is not null)
            {
                return cached;
            }

            var row = await db.OidcSigningKeys
                .Where(x => x.Status == OidcSigningKeyStatuses.Active)
                .OrderByDescending(x => x.ActivatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            row ??= await CreateKeyAsync(cancellationToken);

            var material = ToMaterial(row);
            cache.Set(CacheKey, material, TimeSpan.FromMinutes(30));
            return material;
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<IReadOnlyList<string>> GetPublicJwksAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        return await db.OidcSigningKeys
            .AsNoTracking()
            .Where(x => x.Status == OidcSigningKeyStatuses.Active
                        || (x.Status == OidcSigningKeyStatuses.Retiring
                            && (x.RetireAt == null || x.RetireAt > now)))
            .OrderByDescending(x => x.Status == OidcSigningKeyStatuses.Active)
            .ThenByDescending(x => x.ActivatedAt)
            .Select(x => x.PublicJwk)
            .ToListAsync(cancellationToken);
    }

    /// <summary>把到期的 retiring 标记为 retired，并删除退休超过 30 天的密钥。</summary>
    public async Task PurgeAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var retireCutoff = now.AddDays(-30);

        await db.OidcSigningKeys
            .Where(x => x.Status == OidcSigningKeyStatuses.Retiring
                        && x.RetireAt != null
                        && x.RetireAt <= now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, OidcSigningKeyStatuses.Retired)
                    .SetProperty(x => x.RetiredAt, now),
                cancellationToken);

        await db.OidcSigningKeys
            .Where(x => x.Status == OidcSigningKeyStatuses.Retired
                        && x.RetiredAt != null
                        && x.RetiredAt < retireCutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<SigningKeyMaterial> RotateAsync(CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var now = clock.UtcNow;
            var activeKeys = await db.OidcSigningKeys
                .Where(x => x.Status == OidcSigningKeyStatuses.Active)
                .ToListAsync(cancellationToken);

            foreach (var key in activeKeys)
            {
                key.Status = OidcSigningKeyStatuses.Retiring;
                key.RetireAt = now + RetireWindow;
            }

            var created = await CreateKeyAsync(cancellationToken, save: false);
            await db.SaveChangesAsync(cancellationToken);

            cache.Remove(CacheKey);
            logger.LogInformation("OIDC 签名密钥已轮换，新 kid={Kid}。", created.Kid);

            var material = ToMaterial(created);
            cache.Set(CacheKey, material, TimeSpan.FromMinutes(30));
            return material;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// 校验 id_token_hint。签名/issuer/aud 必须有效；过期单独返回 Expired，
    /// 由退出端点降级为确认页（B37/A17）。
    /// expectedClientId 为空时只校验签名与 issuer，客户端从 aud 读取。
    /// </summary>
    public async Task<IdTokenHintValidation> ValidateIdTokenHintAsync(
        string token,
        string issuer,
        string? expectedClientId,
        CancellationToken cancellationToken)
    {
        var expectedAudience = string.IsNullOrWhiteSpace(expectedClientId) ? null : expectedClientId;
        var keys = await LoadValidationKeysAsync(cancellationToken);
        if (keys.Count == 0)
        {
            return new IdTokenHintValidation(IdTokenHintStatus.Invalid, null);
        }

        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = expectedAudience is not null,
            ValidAudience = expectedAudience,
            ValidateLifetime = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = keys,
            ValidAlgorithms = [Algorithm],
            ClockSkew = TimeSpan.FromMinutes(5),
        };

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, parameters);
        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwt)
        {
            logger.LogWarning(result.Exception, "id_token_hint 校验失败。");
            return new IdTokenHintValidation(IdTokenHintStatus.Invalid, null);
        }

        var clientId = expectedAudience ?? jwt.Audiences.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return new IdTokenHintValidation(IdTokenHintStatus.Invalid, null);
        }

        var hint = new IdTokenHint(
            clientId,
            jwt.Subject,
            jwt.GetClaim("sid")?.Value,
            jwt.ValidTo);

        var status = jwt.ValidTo < clock.UtcNow.AddMinutes(-5)
            ? IdTokenHintStatus.Expired
            : jwt.ValidFrom > clock.UtcNow.AddMinutes(5)
                ? IdTokenHintStatus.Invalid
                : IdTokenHintStatus.Valid;

        return new IdTokenHintValidation(status, hint);
    }

    private async Task<List<SecurityKey>> LoadValidationKeysAsync(CancellationToken cancellationToken)
    {
        var jwks = await GetPublicJwksAsync(cancellationToken);
        var keys = new List<SecurityKey>(jwks.Count);

        foreach (var json in jwks)
        {
            var jwk = JsonSerializer.Deserialize<JsonWebKey>(json);
            if (jwk is not null)
            {
                keys.Add(jwk);
            }
        }

        return keys;
    }

    private async Task<OidcSigningKey> CreateKeyAsync(
        CancellationToken cancellationToken,
        bool save = true)
    {
        var now = clock.UtcNow;

        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(includePrivateParameters: false);

        var jwk = new JsonWebKey
        {
            Kty = "RSA",
            Use = "sig",
            Alg = Algorithm,
            N = Base64UrlEncoder.Encode(parameters.Modulus),
            E = Base64UrlEncoder.Encode(parameters.Exponent),
        };

        var kid = Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint());
        jwk.Kid = kid;

        var row = new OidcSigningKey
        {
            Id = Guid.CreateVersion7(),
            Kid = kid,
            Alg = Algorithm,
            PublicJwk = JsonSerializer.Serialize(jwk, JwkJsonOptions),
            PrivateKeyProtected = protector.Protect(rsa.ExportPkcs8PrivateKeyPem()),
            Status = OidcSigningKeyStatuses.Active,
            CreatedAt = now,
            ActivatedAt = now,
        };

        db.OidcSigningKeys.Add(row);

        if (save)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return row;
    }

    private SigningKeyMaterial ToMaterial(OidcSigningKey row)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(protector.Unprotect(row.PrivateKeyProtected));

        var key = new RsaSecurityKey(rsa) { KeyId = row.Kid };
        return new SigningKeyMaterial(row.Kid, row.Alg, new SigningCredentials(key, row.Alg));
    }
}

public sealed record SigningKeyMaterial(
    string Kid,
    string Algorithm,
    SigningCredentials Credentials);

public sealed record IdTokenHint(
    string ClientId,
    string Subject,
    string? SessionId,
    DateTime ExpiresAt);

public enum IdTokenHintStatus
{
    Valid,
    Expired,
    Invalid,
}

/// <summary>hint 校验结果：过期但签名有效单独区分，退出时可降级为确认页而不是直接失败。</summary>
public sealed record IdTokenHintValidation(IdTokenHintStatus Status, IdTokenHint? Hint);
