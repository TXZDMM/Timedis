using System;
using System.Globalization;
using System.Net;

namespace Timedis;

/// <summary>通过 HTTP Date 响应头估算校准服务器与本机时间差，不修改…</summary>
internal static class TimeCalibration
{
    private static bool _tlsConfigured;

    /// <summary>net48 在老系统上默认可能仍是 TLS 1.0，这里显式打开 1.2 /…</summary>
    private static void EnsureTls()
    {
        if (_tlsConfigured) return;
        _tlsConfigured = true;
        try
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } // 3072 = Tls12，net40 枚举里没有该成员
            catch (Exception) { /* 旧框架不支持 TLS1.2 时保持原值 */ }
        }
        catch (Exception ex)
        {
            ConfigStore.Log("启用 TLS 1.2 失败：" + ex.Message);
        }
        try
        {
            // TLS 1.3 的枚举值在 net48 的 SslProtocols 中没有…
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)0x3000;
        }
        catch { /* 平台不支持 TLS 1.3 时忽略 */ }
    }

    public static TimeSpan QueryOffset(string server)
    {
        string url = NormalizeUrl(server);
        EnsureTls();

        // HEAD 最省流量
        try
        {
            return QueryOnce(url, "HEAD");
        }
        catch (Exception headEx)
        {
            try
            {
                return QueryOnce(url, "GET");
            }
            catch (Exception getEx)
            {
                throw new InvalidOperationException(headEx.Message + "（GET 回退同样失败：" + getEx.Message + "）", getEx);
            }
        }
    }

    private static TimeSpan QueryOnce(string url, string method)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = method;
        request.Timeout = 5000;
        request.ReadWriteTimeout = 5000;
        request.UserAgent = "Timedis/1.0";
        request.AllowAutoRedirect = true;
        request.KeepAlive = false;

        DateTime sentAt = DateTime.UtcNow;
        using var response = (HttpWebResponse)request.GetResponse();
        DateTime receivedAt = DateTime.UtcNow;
        string? dateHeader = response.Headers[HttpResponseHeader.Date];
        if (string.IsNullOrWhiteSpace(dateHeader) ||
            !DateTime.TryParse(dateHeader, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime serverUtc))
            throw new InvalidOperationException("HTTP 响应缺少有效的 Date 时间头。");

        DateTime midpoint = sentAt.AddTicks((receivedAt - sentAt).Ticks / 2);
        return serverUtc - midpoint;
    }

    private static string NormalizeUrl(string server)
    {
        string value = (server ?? string.Empty).Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            value = "https://" + value.TrimStart('/');
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri))
                throw new UriFormatException("校准服务器地址无效。");
        }
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            throw new UriFormatException("校准服务器仅支持 HTTP 或 HTTPS 地址。");
        return uri.ToString();
    }
}
