using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Timedis;

/// <summary>
/// 轻量 JSON 序列化器，仅服务于 AppConfig 配置对象。
/// 无外部依赖，兼容 .NET Framework，输出字段命名与旧版 System.Text.Json 保持一致（PascalCase、枚举转字符串）。
/// </summary>
internal static class JsonMini
{
    public static string SerializeConfig(AppConfig c)
    {
        var sb = new StringBuilder(512);
        sb.AppendLine("{");
        AppendBool(sb, "ShowSeconds", c.ShowSeconds, false);
        AppendBool(sb, "Use24Hour", c.Use24Hour, false);
        AppendString(sb, "FontName", c.FontName, false);
        AppendNumber(sb, "FontSize", c.FontSize.ToString("0.#", CultureInfo.InvariantCulture), false);
        AppendBool(sb, "FontBold", c.FontBold, false);
        AppendNumber(sb, "TextColorArgb", c.TextColorArgb.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "OutlineColorArgb", c.OutlineColorArgb.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "OutlineWidth", c.OutlineWidth.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "BgColorArgb", c.BgColorArgb.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "BgAlpha", c.BgAlpha.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "Opacity", c.Opacity.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "WindowScalePercent", c.WindowScalePercent.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "WindowWidth", c.WindowWidth.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "WindowHeight", c.WindowHeight.ToString(CultureInfo.InvariantCulture), false);
        AppendString(sb, "Position", c.Position.ToString(), false);
        AppendNumber(sb, "WindowX", c.WindowX.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "WindowY", c.WindowY.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "ScreenIndex", c.ScreenIndex.ToString(CultureInfo.InvariantCulture), false);
        AppendBool(sb, "Topmost", c.Topmost, false);
        AppendBool(sb, "MousePierce", c.MousePierce, false);
        AppendBool(sb, "AutoStart", c.AutoStart, true);
        sb.Append('}');
        return sb.ToString();
    }

    public static AppConfig DeserializeConfig(string json)
    {
        var c = new AppConfig();
        if (string.IsNullOrEmpty(json)) return c;
        foreach (Match m in Regex.Matches(json,
            "\"([A-Za-z0-9_]+)\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\"|-?\\d+(?:\\.\\d+)?|true|false|null)"))
        {
            string key = m.Groups[1].Value;
            string raw = m.Groups[2].Value;
            try
            {
                switch (key)
                {
                    case "ShowSeconds": c.ShowSeconds = ParseBool(raw, c.ShowSeconds); break;
                    case "Use24Hour": c.Use24Hour = ParseBool(raw, c.Use24Hour); break;
                    case "FontName": { string s = ParseString(raw); if (!string.IsNullOrWhiteSpace(s)) c.FontName = s; break; }
                    case "FontSize": c.FontSize = ParseFloat(raw, c.FontSize); break;
                    case "FontBold": c.FontBold = ParseBool(raw, c.FontBold); break;
                    case "TextColorArgb": c.TextColorArgb = ParseInt(raw, c.TextColorArgb); break;
                    case "OutlineColorArgb": c.OutlineColorArgb = ParseInt(raw, c.OutlineColorArgb); break;
                    case "OutlineWidth": c.OutlineWidth = ParseInt(raw, c.OutlineWidth); break;
                    case "BgColorArgb": c.BgColorArgb = ParseInt(raw, c.BgColorArgb); break;
                    case "BgAlpha": c.BgAlpha = ParseInt(raw, c.BgAlpha); break;
                    case "Opacity": c.Opacity = ParseInt(raw, c.Opacity); break;
                    case "WindowScalePercent": c.WindowScalePercent = ParseInt(raw, c.WindowScalePercent); break;
                    case "WindowWidth": c.WindowWidth = ParseInt(raw, c.WindowWidth); break;
                    case "WindowHeight": c.WindowHeight = ParseInt(raw, c.WindowHeight); break;
                    case "Position": { string s = ParseString(raw); if (Enum.TryParse(s, true, out PositionPreset pp)) c.Position = pp; break; }
                    case "WindowX": c.WindowX = ParseInt(raw, c.WindowX); break;
                    case "WindowY": c.WindowY = ParseInt(raw, c.WindowY); break;
                    case "ScreenIndex": c.ScreenIndex = ParseInt(raw, c.ScreenIndex); break;
                    case "Topmost": c.Topmost = ParseBool(raw, c.Topmost); break;
                    case "MousePierce": c.MousePierce = ParseBool(raw, c.MousePierce); break;
                    case "AutoStart": c.AutoStart = ParseBool(raw, c.AutoStart); break;
                }
            }
            catch { /* 单个字段解析失败跳过，不影响其他字段 */ }
        }
        return c;
    }

    private static void AppendBool(StringBuilder sb, string k, bool v, bool last)
    {
        sb.Append("  \"").Append(k).Append("\": ").Append(v ? "true" : "false");
        sb.Append(last ? '\n' : ',');
        if (!last) sb.Append('\n');
    }
    private static void AppendString(StringBuilder sb, string k, string v, bool last)
    {
        sb.Append("  \"").Append(k).Append("\": \"").Append(Escape(v)).Append('"');
        sb.Append(last ? '\n' : ',');
        if (!last) sb.Append('\n');
    }
    private static void AppendNumber(StringBuilder sb, string k, string num, bool last)
    {
        sb.Append("  \"").Append(k).Append("\": ").Append(num);
        sb.Append(last ? '\n' : ',');
        if (!last) sb.Append('\n');
    }

    private static string Escape(string s) =>
        s == null ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string ParseString(string raw) =>
        raw == "null" ? "" : raw.Substring(1, raw.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");

    private static bool ParseBool(string raw, bool d) =>
        raw == "true" ? true : raw == "false" ? false : d;

    private static int ParseInt(string raw, int d)
    {
        if (raw == "null") return d;
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : d;
    }

    private static float ParseFloat(string raw, float d)
    {
        if (raw == "null") return d;
        return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : d;
    }

    // ---- 兼容 .NET Framework 的 Clamp 重载（替代 Math.Clamp） ----
    public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    public static decimal Clamp(decimal v, decimal min, decimal max) => v < min ? min : (v > max ? max : v);
}
