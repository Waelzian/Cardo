using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data.Entities;

namespace Cardo.Platform.Notifications;

internal static class AlertChannelPayloads
{
    public static HttpRequestMessage BuildRequest(
        string kind,
        Uri targetUri,
        string? secret,
        AlertNotificationMessage message)
    {
        return kind switch
        {
            AlertChannelKinds.Feishu => BuildFeishuRequest(targetUri, secret, message),
            AlertChannelKinds.DingTalk => BuildDingTalkRequest(targetUri, secret, message),
            AlertChannelKinds.WeCom => BuildWeComRequest(targetUri, message),
            AlertChannelKinds.Slack => BuildSlackRequest(targetUri, message),
            _ => BuildWebhookRequest(targetUri, secret, message),
        };
    }

    public static void ValidateResponseBody(string kind, string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return;
        }

        if (kind is not (AlertChannelKinds.Feishu or AlertChannelKinds.DingTalk or AlertChannelKinds.WeCom))
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(responseBody);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (kind == AlertChannelKinds.Feishu)
            {
                if (TryGetInt(root, "code", out var code) && code != 0)
                {
                    throw new InvalidOperationException(
                        $"飞书返回错误码 {code}：{ReadText(root, "msg") ?? "未知错误"}");
                }

                if (TryGetInt(root, "StatusCode", out var statusCode) && statusCode != 0)
                {
                    throw new InvalidOperationException(
                        $"飞书返回错误码 {statusCode}：{ReadText(root, "StatusMessage") ?? "未知错误"}");
                }

                return;
            }

            if (TryGetInt(root, "errcode", out var errcode) && errcode != 0)
            {
                throw new InvalidOperationException(
                    $"平台返回错误码 {errcode}：{ReadText(root, "errmsg") ?? "未知错误"}");
            }
        }
        catch (JsonException)
        {
            // 非 JSON 成功响应按 HTTP 状态码判断。
        }
    }

    private static HttpRequestMessage BuildFeishuRequest(
        Uri targetUri,
        string? secret,
        AlertNotificationMessage message)
    {
        var template = message.Resolved
            ? "green"
            : message.Severity == AlertChannelSeverities.Critical ? "red" : "orange";

        var markdown = BuildMarkdownLines(message);
        var card = new
        {
            header = new
            {
                template,
                title = new { tag = "plain_text", content = message.Title },
            },
            elements = new object[]
            {
                new { tag = "markdown", content = markdown },
            },
        };

        object payload;
        if (!string.IsNullOrWhiteSpace(secret))
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var key = Encoding.UTF8.GetBytes($"{timestamp}\n{secret}");
            using var hmac = new HMACSHA256(key);
            var sign = Convert.ToBase64String(hmac.ComputeHash([]));
            payload = new { timestamp, sign, msg_type = "interactive", card };
        }
        else
        {
            payload = new { msg_type = "interactive", card };
        }

        return CreateJsonPost(targetUri, payload);
    }

    private static HttpRequestMessage BuildDingTalkRequest(
        Uri targetUri,
        string? secret,
        AlertNotificationMessage message)
    {
        var uri = targetUri;
        if (!string.IsNullOrWhiteSpace(secret))
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var stringToSign = $"{timestamp}\n{secret}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign));
            var sign = Uri.EscapeDataString(Convert.ToBase64String(hash));
            var separator = string.IsNullOrEmpty(targetUri.Query) ? "?" : "&";
            uri = new Uri($"{targetUri}{separator}timestamp={timestamp}&sign={sign}", UriKind.Absolute);
        }

        var text = $"### {message.Title}\n\n{BuildMarkdownLines(message)}";
        var payload = new
        {
            msgtype = "markdown",
            markdown = new { title = message.Title, text },
        };

        return CreateJsonPost(uri, payload);
    }

    private static HttpRequestMessage BuildWeComRequest(
        Uri targetUri,
        AlertNotificationMessage message)
    {
        var color = message.Resolved ? "info" : "warning";
        var stateLabel = message.Resolved ? "已恢复" : "触发中";
        var header = $"### {message.Title}\n> 状态：<font color=\"{color}\">{stateLabel}</font>";
        var content = $"{header}\n{BuildMarkdownLines(message)}";

        return CreateJsonPost(targetUri, new
        {
            msgtype = "markdown",
            markdown = new { content },
        });
    }

    private static HttpRequestMessage BuildSlackRequest(
        Uri targetUri,
        AlertNotificationMessage message)
    {
        var color = message.Resolved
            ? "#2f7d4f"
            : message.Severity == AlertChannelSeverities.Critical ? "#b3261e" : "#d97706";

        var fields = new List<object>
        {
            new { title = "状态", value = message.Resolved ? "已恢复" : "触发中", @short = true },
            new { title = "级别", value = message.Severity, @short = true },
            new { title = "对象", value = $"{message.SubjectType} / {message.SubjectName}", @short = true },
            new { title = "类型", value = message.EventKind, @short = true },
        };

        if (message.Fields is not null)
        {
            foreach (var (k, v) in message.Fields)
            {
                fields.Add(new { title = k, value = v, @short = true });
            }
        }

        return CreateJsonPost(targetUri, new
        {
            text = message.Title,
            attachments = new[]
            {
                new
                {
                    color,
                    title = message.Summary,
                    fields,
                    ts = message.StartedAt.ToUnixTimeSeconds(),
                },
            },
        });
    }

    private static HttpRequestMessage BuildWebhookRequest(
        Uri targetUri,
        string? secret,
        AlertNotificationMessage message)
    {
        var body = JsonSerializer.Serialize(new
        {
            evt = message.EventKind,
            resolved = message.Resolved,
            severity = message.Severity,
            title = message.Title,
            summary = message.Summary,
            subject = new { type = message.SubjectType, name = message.SubjectName },
            startedAt = message.StartedAt,
            resolvedAt = message.ResolvedAt,
            fields = message.Fields,
            detail = message.Detail,
        });

        var request = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

        if (!string.IsNullOrWhiteSpace(secret))
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var sigBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"));
            request.Headers.TryAddWithoutValidation("X-Cardo-Timestamp", timestamp);
            request.Headers.TryAddWithoutValidation("X-Cardo-Signature", $"sha256={Convert.ToHexStringLower(sigBytes)}");
        }

        return request;
    }

    private static HttpRequestMessage CreateJsonPost(Uri targetUri, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var request = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static string BuildMarkdownLines(AlertNotificationMessage message)
    {
        var lines = new List<string>
        {
            $"**摘要**：{message.Summary}",
            $"**状态**：{(message.Resolved ? "已恢复" : "触发中")}　**级别**：{message.Severity}",
            $"**对象**：{message.SubjectType} / {message.SubjectName}",
            $"**开始时间**：{message.StartedAt:yyyy-MM-dd HH:mm:ss} UTC",
        };

        if (message.Resolved && message.ResolvedAt is { } resolvedAt)
        {
            lines.Add($"**恢复时间**：{resolvedAt:yyyy-MM-dd HH:mm:ss} UTC");
        }

        if (message.Fields is not null)
        {
            foreach (var (key, value) in message.Fields)
            {
                lines.Add($"**{key}**：{value}");
            }
        }

        return string.Join('\n', lines);
    }

    private static bool TryGetInt(JsonElement root, string property, out int value)
    {
        if (root.TryGetProperty(property, out var element) && element.TryGetInt32(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    private static string? ReadText(JsonElement root, string property)
        => root.TryGetProperty(property, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;
}
