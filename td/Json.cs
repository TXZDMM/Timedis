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
        AppendBool(sb, "AutoStart", c.AutoStart, false);
        AppendBool(sb, "ClockNoticeFromLeft", c.ClockNoticeFromLeft, false);
        AppendBool(sb, "MouseAvoidance", c.MouseAvoidance, false);
        AppendBool(sb, "NoticeMovesClock", c.NoticeMovesClock, false);
        AppendNumber(sb, "MouseAvoidanceDelaySeconds", c.MouseAvoidanceDelaySeconds.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "MouseAvoidanceTileSize", c.MouseAvoidanceTileSize.ToString(CultureInfo.InvariantCulture), false);
        AppendBool(sb, "AllowMultipleInstances", c.AllowMultipleInstances, false);
        AppendBool(sb, "ShowAmPm", c.ShowAmPm, false);
        AppendBool(sb, "ShowDate", c.ShowDate, false);
        AppendString(sb, "DatePosition", c.DatePosition.ToString(), false);
        AppendBool(sb, "ShowYear", c.ShowYear, false);
        AppendBool(sb, "ShowMonth", c.ShowMonth, false);
        AppendBool(sb, "ShowDay", c.ShowDay, false);
        AppendBool(sb, "AllowOffscreenText", c.AllowOffscreenText, false);
        AppendString(sb, "ClockTextAlign", c.ClockTextAlign.ToString(), false);
        AppendString(sb, "DateTextAlign", c.DateTextAlign.ToString(), false);
        AppendString(sb, "TimeCalibration", c.TimeCalibration.ToString(), false);
        AppendString(sb, "TimeServer", c.TimeServer, false);
        AppendString(sb, "TemporaryDisabledUntil", c.TemporaryDisabledUntil.ToString("o", CultureInfo.InvariantCulture), false);
        AppendString(sb, "DisabledForDate", c.DisabledForDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), false);
        sb.Append("  \"ClockRules\": [");
        for (int i = 0; i < c.ClockRules.Count; i++)
        {
            var rule = c.ClockRules[i];
            if (i > 0) sb.Append(',');
            sb.Append("{\"DayMode\":\"").Append(rule.DayMode).Append("\",\"SpecificDate\":\"")
                .Append(rule.SpecificDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                .Append("\",\"TimeMinutes\":").Append(rule.TimeMinutes.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Text\":\"").Append(Escape(rule.Text)).Append("\",\"TextColorArgb\":")
                .Append(rule.TextColorArgb.ToString(CultureInfo.InvariantCulture))
                .Append(",\"DisplaySeconds\":").Append(rule.DisplaySeconds.ToString(CultureInfo.InvariantCulture))
                .Append(",\"RepeatMode\":\"").Append(rule.RepeatMode)
                .Append("\",\"PlaySound\":").Append(rule.PlaySound ? "true" : "false")
                .Append(",\"LastTriggeredDate\":\"")
                .Append(rule.LastTriggeredDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append("\"}");
        }
        sb.AppendLine("]");
        sb.Append('}');
        return sb.ToString();
    }

    public static string SerializeClockRules(System.Collections.Generic.List<ClockRule> rules)
    {
        var config = new AppConfig { ClockRules = rules };
        return SerializeConfig(config);
    }

    public static AppConfig DeserializeConfig(string json)
    {
        var c = new AppConfig();
        if (string.IsNullOrEmpty(json)) return c;
        // 只解析顶层字段：ClockRules 数组里的条目字段（如 TextColorArgb）不能反过来覆盖顶层配置
        int rulesIndex = json.IndexOf("\"ClockRules\"", StringComparison.Ordinal);
        string topLevel = rulesIndex > 0 ? json.Substring(0, rulesIndex) : json;
        foreach (Match m in Regex.Matches(topLevel,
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
                    case "ClockNoticeFromLeft": c.ClockNoticeFromLeft = ParseBool(raw, c.ClockNoticeFromLeft); break;
                    case "MouseAvoidance": c.MouseAvoidance = ParseBool(raw, c.MouseAvoidance); break;
                    case "NoticeMovesClock": c.NoticeMovesClock = ParseBool(raw, c.NoticeMovesClock); break;
                    case "MouseAvoidanceDelaySeconds": c.MouseAvoidanceDelaySeconds = ParseInt(raw, c.MouseAvoidanceDelaySeconds); break;
                    case "MouseAvoidanceTileSize": c.MouseAvoidanceTileSize = ParseInt(raw, c.MouseAvoidanceTileSize); break;
                    case "AllowMultipleInstances": c.AllowMultipleInstances = ParseBool(raw, c.AllowMultipleInstances); break;
                    case "ShowAmPm": c.ShowAmPm = ParseBool(raw, c.ShowAmPm); break;
                    case "ShowDate": c.ShowDate = ParseBool(raw, c.ShowDate); break;
                    case "DatePosition": { string s = ParseString(raw); if (Enum.TryParse(s, true, out DatePosition pos)) c.DatePosition = pos; break; }
                    case "ShowYear": c.ShowYear = ParseBool(raw, c.ShowYear); break;
                    case "ShowMonth": c.ShowMonth = ParseBool(raw, c.ShowMonth); break;
                    case "ShowDay": c.ShowDay = ParseBool(raw, c.ShowDay); break;
                    case "AllowOffscreenText": c.AllowOffscreenText = ParseBool(raw, c.AllowOffscreenText); break;
                    case "ClockTextAlign": { string s = ParseString(raw); if (Enum.TryParse(s, true, out TextAlignMode align)) c.ClockTextAlign = align; break; }
                    case "DateTextAlign": { string s = ParseString(raw); if (Enum.TryParse(s, true, out TextAlignMode align)) c.DateTextAlign = align; break; }
                    case "TimeCalibration": { string s = ParseString(raw); if (Enum.TryParse(s, true, out TimeCalibrationMode mode)) c.TimeCalibration = mode; break; }
                    case "TimeServer": c.TimeServer = ParseString(raw); break;
                    case "TemporaryDisabledUntil": { DateTime.TryParse(ParseString(raw), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime until); c.TemporaryDisabledUntil = until; break; }
                    case "DisabledForDate": { DateTime.TryParse(ParseString(raw), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime disabledDate); c.DisabledForDate = disabledDate; break; }
                }
            }
            catch { /* 单个字段解析失败跳过，不影响其他字段 */ }
        }
        var rulesMatch = Regex.Match(json, "\"ClockRules\"\\s*:\\s*\\[(.*?)]", RegexOptions.Singleline);
        if (rulesMatch.Success)
        {
            foreach (Match item in Regex.Matches(rulesMatch.Groups[1].Value, "\\{([^{}]*)\\}"))
            {
                var rule = new ClockRule();
                foreach (Match field in Regex.Matches(item.Groups[1].Value,
                    "\"([A-Za-z0-9_]+)\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\"|-?\\d+(?:\\.\\d+)?|true|false|null)"))
                {
                    string key = field.Groups[1].Value, raw = field.Groups[2].Value;
                    try
                    {
                        switch (key)
                        {
                            case "DayMode": Enum.TryParse(ParseString(raw), true, out ClockDayMode day); rule.DayMode = day; break;
                            case "SpecificDate": DateTime.TryParse(ParseString(raw), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date); if (date != DateTime.MinValue) rule.SpecificDate = date; break;
                            case "TimeMinutes": rule.TimeMinutes = ParseInt(raw, rule.TimeMinutes); break;
                            case "Text": rule.Text = ParseString(raw); break;
                            case "TextColorArgb": rule.TextColorArgb = ParseInt(raw, rule.TextColorArgb); break;
                            case "DisplaySeconds": rule.DisplaySeconds = ParseInt(raw, rule.DisplaySeconds); break;
                            case "RepeatMode": Enum.TryParse(ParseString(raw), true, out ClockRepeatMode repeat); rule.RepeatMode = repeat; break;
                            case "PlaySound": rule.PlaySound = ParseBool(raw, rule.PlaySound); break;
                            case "LastTriggeredDate": DateTime.TryParse(ParseString(raw), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime last); rule.LastTriggeredDate = last;
                                break;
                        }
                    }
                    catch { }
                }
                c.ClockRules.Add(rule);
            }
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
