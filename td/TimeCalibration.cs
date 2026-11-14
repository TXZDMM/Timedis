using System;
using System.Globalization;
using System.Net;

namespace Timedis;

/// <summary>通过 HTTP Date 响应头估算校准服务器与本机时间差，不修改 Windows 系统时钟。</summary>
internal static class TimeCalibration
{
    public static TimeSpan QueryOffset(string server)
    {
        string url = NormalizeUrl(server);
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = "HEAD";
        request.Timeout = 5000;
        request.ReadWriteTimeout = 5000;
        request.UserAgent = "Timedis/1.0";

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
