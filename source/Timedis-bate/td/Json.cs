using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Timedis;

/// <summary>轻量 JSON 序列化器，仅服务于 AppConfig 配置对象</summary>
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
        AppendBool(sb, "ShowWeekday", c.ShowWeekday, false);
        AppendBool(sb, "AllowOffscreenText", c.AllowOffscreenText, false);
        AppendString(sb, "ClockTextAlign", c.ClockTextAlign.ToString(), false);
        AppendString(sb, "DateTextAlign", c.DateTextAlign.ToString(), false);
        AppendString(sb, "TimeCalibration", c.TimeCalibration.ToString(), false);
        AppendString(sb, "TimeServer", c.TimeServer, false);
        AppendString(sb, "TemporaryDisabledUntil", c.TemporaryDisabledUntil.ToString("o", CultureInfo.InvariantCulture), false);
        AppendString(sb, "DisabledForDate", c.DisabledForDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), false);
        AppendBool(sb, "PixelShiftEnabled", c.PixelShiftEnabled, false);
        AppendNumber(sb, "PixelShiftAmplitude", c.PixelShiftAmplitude.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "PixelShiftIntervalSeconds", c.PixelShiftIntervalSeconds.ToString(CultureInfo.InvariantCulture), false);
        AppendBool(sb, "LayerFullscreen", c.LayerFullscreen, false);
        AppendBool(sb, "LayerVideo", c.LayerVideo, false);
        AppendBool(sb, "LayerClassroom", c.LayerClassroom, false);
        AppendBool(sb, "AdaptiveWindowState", c.AdaptiveWindowState, false);
        AppendString(sb, "AvoidCornerMode", c.AvoidCornerMode.ToString(), false);
        AppendNumber(sb, "AvoidOffset", c.AvoidOffset.ToString(CultureInfo.InvariantCulture), false);
        AppendBool(sb, "HideInFullscreen", c.HideInFullscreen, false);
        AppendBool(sb, "WrapText", c.WrapText, false);
        AppendNumber(sb, "PlainBgWidth", c.PlainBgWidth.ToString(CultureInfo.InvariantCulture), false);
        AppendNumber(sb, "PlainBgHeight", c.PlainBgHeight.ToString(CultureInfo.InvariantCulture), false);
        AppendBool(sb, "RepeatNotice", c.RepeatNotice, false);
        AppendNumber(sb, "RepeatNoticeIntervalSeconds", c.RepeatNoticeIntervalSeconds.ToString(CultureInfo.InvariantCulture), false);
        AppendString(sb, "CustomSoundFile", c.CustomSoundFile, false);
        AppendBool(sb, "CharByChar", c.CharByChar, false);
        AppendNumber(sb, "CharStepMs", c.CharStepMs.ToString(CultureInfo.InvariantCulture), false);
        AppendBool(sb, "BannerScroll", c.BannerScroll, false);
        AppendBool(sb, "BannerRightToLeft", c.BannerRightToLeft, false);
        AppendNumber(sb, "BannerSpeedMs", c.BannerSpeedMs.ToString(CultureInfo.InvariantCulture), false);
        AppendString(sb, "NoticeDir", c.NoticeDir.ToString(), false);
        AppendBool(sb, "CmdAfterNotice", c.CmdAfterNotice, false);
        AppendString(sb, "CmdText", c.CmdText, false);
        AppendBool(sb, "CmdAsAdmin", c.CmdAsAdmin, false);
        AppendNumber(sb, "ThemeMode", c.ThemeMode.ToString(CultureInfo.InvariantCulture), false);
        AppendBool(sb, "EffectsMigrated", c.EffectsMigrated, false);
        sb.Append("  \"ClockRules\": [");
        for (int i = 0; i < c.ClockRules.Count; i++)
        {
            var rule = c.ClockRules[i];
            if (i > 0) sb.Append(',');
            sb.Append("{\"DayMode\":\"").Append(rule.DayMode).Append("\",\"SpecificDate\":\"")
                .Append(rule.SpecificDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                .Append("\",\"TimeMinutes\":").Append(rule.TimeMinutes.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Text\":\"").Append(Escape(rule.Text)).Append('"')
                .Append(",\"DisplaySeconds\":").Append(rule.DisplaySeconds.ToString(CultureInfo.InvariantCulture))
                .Append(",\"RepeatMode\":\"").Append(rule.RepeatMode)
                .Append("\",\"EnabledRepeatMode\":\"").Append(rule.EnabledRepeatMode)
                .Append("\",\"PlaySound\":").Append(rule.PlaySound ? "true" : "false")
                .Append(",\"LastTriggeredDate\":\"")
                .Append(rule.LastTriggeredDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                .Append("\",\"RepeatNotice\":").Append(rule.RepeatNotice ? "true" : "false")
                .Append(",\"RepeatNoticeIntervalSeconds\":").Append(rule.RepeatNoticeIntervalSeconds.ToString(CultureInfo.InvariantCulture))
                .Append(",\"CharByChar\":").Append(rule.CharByChar ? "true" : "false")
                .Append(",\"CharStepMs\":").Append(rule.CharStepMs.ToString(CultureInfo.InvariantCulture))
                .Append(",\"BannerScroll\":").Append(rule.BannerScroll ? "true" : "false")
                .Append(",\"BannerRightToLeft\":").Append(rule.BannerRightToLeft ? "true" : "false")
                .Append(",\"BannerSpeedMs\":").Append(rule.BannerSpeedMs.ToString(CultureInfo.InvariantCulture))
                .Append(",\"NoticeDir\":\"").Append(rule.NoticeDir)
                .Append("\",\"CustomSoundFile\":\"").Append(Escape(rule.CustomSoundFile ?? ""))
                .Append("\",\"CmdAfterNotice\":").Append(rule.CmdAfterNotice ? "true" : "false")
                .Append(",\"CmdText\":\"").Append(Escape(rule.CmdText ?? ""))
                .Append("\",\"CmdAsAdmin\":").Append(rule.CmdAsAdmin ? "true" : "false")
                .Append('}');
        }
        sb.AppendLine("]");
        sb.Append('}');
        return sb.ToString();
    }

    public static AppConfig DeserializeConfig(string json)
    {
        var c = new AppConfig();
        if (json == null) throw new FormatException("配置文件为空");
        ValidateConfigJson(json);
        // 只解析顶层字段：ClockRules 数组里的条目字段不能反过来覆盖顶层配置
        int rulesIndex = json.IndexOf("\"ClockRules\"", StringComparison.Ordinal);
        string topLevel = rulesIndex > 0 ? json.Substring(0, rulesIndex) : json;
        foreach (Match m in Regex.Matches(topLevel,
            "\"([A-Za-z0-9_]+)\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\"|\\{|\\[|-?\\d+(?:\\.\\d+)?|true|false|null)"))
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
                    case "Position": c.Position = ParseEnum(raw, c.Position); break;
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
                    case "DatePosition": c.DatePosition = ParseEnum(raw, c.DatePosition); break;
                    case "ShowYear": c.ShowYear = ParseBool(raw, c.ShowYear); break;
                    case "ShowMonth": c.ShowMonth = ParseBool(raw, c.ShowMonth); break;
                    case "ShowDay": c.ShowDay = ParseBool(raw, c.ShowDay); break;
                    case "ShowWeekday": c.ShowWeekday = ParseBool(raw, c.ShowWeekday); break;
                    case "AllowOffscreenText": c.AllowOffscreenText = ParseBool(raw, c.AllowOffscreenText); break;
                    case "ClockTextAlign": c.ClockTextAlign = ParseEnum(raw, c.ClockTextAlign); break;
                    case "DateTextAlign": c.DateTextAlign = ParseEnum(raw, c.DateTextAlign); break;
                    case "TimeCalibration": c.TimeCalibration = ParseEnum(raw, c.TimeCalibration); break;
                    case "TimeServer": c.TimeServer = ParseString(raw); break;
                    case "TemporaryDisabledUntil": c.TemporaryDisabledUntil = ParseDateValue(raw, c.TemporaryDisabledUntil, DateTimeStyles.RoundtripKind); break;
                    case "DisabledForDate": c.DisabledForDate = ParseDateValue(raw, c.DisabledForDate, DateTimeStyles.None); break;
                    case "PixelShiftEnabled": c.PixelShiftEnabled = ParseBool(raw, c.PixelShiftEnabled); break;
                    case "PixelShiftAmplitude": c.PixelShiftAmplitude = ParseInt(raw, c.PixelShiftAmplitude); break;
                    case "PixelShiftIntervalSeconds": c.PixelShiftIntervalSeconds = ParseInt(raw, c.PixelShiftIntervalSeconds); break;
                    case "LayerFullscreen": c.LayerFullscreen = ParseBool(raw, c.LayerFullscreen); break;
                    case "LayerVideo": c.LayerVideo = ParseBool(raw, c.LayerVideo); break;
                    case "LayerClassroom": c.LayerClassroom = ParseBool(raw, c.LayerClassroom); break;
                    case "AdaptiveWindowState": c.AdaptiveWindowState = ParseBool(raw, c.AdaptiveWindowState); break;
                    case "AvoidCornerMode": c.AvoidCornerMode = ParseEnum(raw, c.AvoidCornerMode); break;
                    case "AvoidOffset": c.AvoidOffset = ParseInt(raw, c.AvoidOffset); break;
                    case "HideInFullscreen": c.HideInFullscreen = ParseBool(raw, c.HideInFullscreen); break;
                    case "WrapText": c.WrapText = ParseBool(raw, c.WrapText); break;
                    case "PlainBgWidth": c.PlainBgWidth = ParseInt(raw, c.PlainBgWidth); break;
                    case "PlainBgHeight": c.PlainBgHeight = ParseInt(raw, c.PlainBgHeight); break;
                    case "RepeatNotice": c.RepeatNotice = ParseBool(raw, c.RepeatNotice); break;
                    case "RepeatNoticeIntervalSeconds": c.RepeatNoticeIntervalSeconds = ParseInt(raw, c.RepeatNoticeIntervalSeconds); break;
                    case "CustomSoundFile": c.CustomSoundFile = ParseString(raw); break;
                    case "CharByChar": c.CharByChar = ParseBool(raw, c.CharByChar); break;
                    case "CharStepMs": c.CharStepMs = ParseInt(raw, c.CharStepMs); break;
                    case "BannerScroll": c.BannerScroll = ParseBool(raw, c.BannerScroll); break;
                    case "BannerRightToLeft": c.BannerRightToLeft = ParseBool(raw, c.BannerRightToLeft); break;
                    case "BannerSpeedMs": c.BannerSpeedMs = ParseInt(raw, c.BannerSpeedMs); break;
                    case "NoticeDir": c.NoticeDir = ParseEnum(raw, c.NoticeDir); break;
                    case "CmdAfterNotice": c.CmdAfterNotice = ParseBool(raw, c.CmdAfterNotice); break;
                    case "CmdText": c.CmdText = ParseString(raw); break;
                    case "CmdAsAdmin": c.CmdAsAdmin = ParseBool(raw, c.CmdAsAdmin); break;
                    case "ThemeMode": c.ThemeMode = ParseInt(raw, c.ThemeMode); break;
                    case "EffectsMigrated": c.EffectsMigrated = ParseBool(raw, c.EffectsMigrated); break;
                }
            }
            catch (Exception ex)
            {
                // 已知字段类型/数值损坏时不再静默跳过：整份配置按损坏隔离并尝试 .bak 恢复
                throw new FormatException("配置字段 " + key + " 解析失败：" + ex.Message, ex);
            }
        }

        // 规则数组：按花括号深度扫描，文本里出现 { } 也不会破坏结构
        string? body = ExtractArrayBody(json, "ClockRules");
        if (body != null)
        {
            foreach (string item in SplitTopLevelObjects(body))
            {
                var rule = new ClockRule();
                foreach (Match field in Regex.Matches(item,
                    "\"([A-Za-z0-9_]+)\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\"|\\{|\\[|-?\\d+(?:\\.\\d+)?|true|false|null)"))
                {
                    string key = field.Groups[1].Value, raw = field.Groups[2].Value;
                    try
                    {
                        switch (key)
                        {
                            case "DayMode": rule.DayMode = ParseEnum(raw, rule.DayMode); break;
                            case "SpecificDate": rule.SpecificDate = ParseDateValue(raw, rule.SpecificDate, DateTimeStyles.None); break;
                            case "TimeMinutes": rule.TimeMinutes = ParseInt(raw, rule.TimeMinutes); break;
                            case "Text": rule.Text = ParseString(raw); break;
                            case "DisplaySeconds": rule.DisplaySeconds = ParseInt(raw, rule.DisplaySeconds); break;
                            case "RepeatMode": rule.RepeatMode = ParseEnum(raw, rule.RepeatMode); break;
                            case "EnabledRepeatMode": rule.EnabledRepeatMode = ParseEnum(raw, rule.EnabledRepeatMode); break;
                            case "PlaySound": rule.PlaySound = ParseBool(raw, rule.PlaySound); break;
                            case "LastTriggeredDate": rule.LastTriggeredDate = ParseDateValue(raw, rule.LastTriggeredDate, DateTimeStyles.None); break;
                            case "RepeatNotice": rule.RepeatNotice = ParseBool(raw, rule.RepeatNotice); break;
                            case "RepeatNoticeIntervalSeconds": rule.RepeatNoticeIntervalSeconds = ParseInt(raw, rule.RepeatNoticeIntervalSeconds); break;
                            case "CharByChar": rule.CharByChar = ParseBool(raw, rule.CharByChar); break;
                            case "CharStepMs": rule.CharStepMs = ParseInt(raw, rule.CharStepMs); break;
                            case "BannerScroll": rule.BannerScroll = ParseBool(raw, rule.BannerScroll); break;
                            case "BannerRightToLeft": rule.BannerRightToLeft = ParseBool(raw, rule.BannerRightToLeft); break;
                            case "BannerSpeedMs": rule.BannerSpeedMs = ParseInt(raw, rule.BannerSpeedMs); break;
                            case "NoticeDir": rule.NoticeDir = ParseEnum(raw, rule.NoticeDir); break;
                            case "CustomSoundFile": rule.CustomSoundFile = ParseString(raw); break;
                            case "CmdAfterNotice": rule.CmdAfterNotice = ParseBool(raw, rule.CmdAfterNotice); break;
                            case "CmdText": rule.CmdText = ParseString(raw); break;
                            case "CmdAsAdmin": rule.CmdAsAdmin = ParseBool(raw, rule.CmdAsAdmin); break;
                        }
                    }
                    catch (Exception ex)
                    {
                        throw new FormatException("提醒字段 " + key + " 解析失败：" + ex.Message, ex);
                    }
                }
                c.ClockRules.Add(rule);
            }
        }
        return c;
    }

    /// <summary>找到 "name" 后的数组体内容（引号内与嵌套结构均正确处理）</summary>
    private static string? ExtractArrayBody(string json, string name)
    {
        int nameIndex = json.IndexOf("\"" + name + "\"", StringComparison.Ordinal);
        if (nameIndex < 0) return null;
        int start = json.IndexOf('[', nameIndex);
        if (start < 0) return null;
        bool inString = false, escape = false;
        int depth = 0;
        for (int i = start; i < json.Length; i++)
        {
            char ch = json[i];
            if (inString)
            {
                if (escape) escape = false;
                else if (ch == '\\') escape = true;
                else if (ch == '"') inString = false;
                continue;
            }
            if (ch == '"') { inString = true; continue; }
            if (ch == '[' || ch == '{') { depth++; continue; }
            if (ch == ']' || ch == '}')
            {
                depth--;
                if (depth == 0) return json.Substring(start + 1, i - start - 1);
            }
        }
        return null;
    }

    /// <summary>把数组体拆成顶层对象文本，字符串内的花括号不参与配对</summary>
    private static List<string> SplitTopLevelObjects(string body)
    {
        var list = new List<string>();
        bool inString = false, escape = false;
        int depth = 0, start = -1;
        for (int i = 0; i < body.Length; i++)
        {
            char ch = body[i];
            if (inString)
            {
                if (escape) escape = false;
                else if (ch == '\\') escape = true;
                else if (ch == '"') inString = false;
                continue;
            }
            if (ch == '"') { inString = true; continue; }
            if (ch == '{')
            {
                if (depth == 0) start = i + 1;
                depth++;
                continue;
            }
            if (ch == '}')
            {
                depth--;
                if (depth == 0 && start >= 0)
                {
                    list.Add(body.Substring(start, i - start));
                    start = -1;
                }
            }
        }
        return list;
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

    private static string Escape(string s)
    {
        if (s == null) return "";
        // 先处理控制字符，再转义反斜杠与引号
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }


    // ===== 配置结构校验 =====
    // 旧实现用正则在文本里“捡”字段，截断/花括号不配对/尾逗号等损坏会被静默忽略并当成默认值。
    // 这里先用严格的迷你 JSON 语法扫描确认整体结构合法，再交给字段解析；结构损坏直接抛异常，
    // 由 AppConfig.Load 走“改名 .corrupt-… 保全现场 → 尝试 .bak 恢复 → 否则默认配置”的流程。
    private static void ValidateConfigJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("配置文件为空");
        if (json[0] == '\uFEFF') json = json.Substring(1);
        int i = 0;
        SkipJsonWhitespace(json, ref i);
        if (i >= json.Length || json[i] != '{') throw new FormatException("配置顶层必须是 JSON 对象");
        ParseJsonValue(json, ref i, 0);
        SkipJsonWhitespace(json, ref i);
        if (i != json.Length) throw new FormatException("JSON 对象结束后存在多余内容");
        int rulesValue = FindTopLevelValueStart(json, "ClockRules");
        if (rulesValue >= 0 && json[rulesValue] != '[')
            throw new FormatException("ClockRules 必须是数组");
    }

    private static void SkipJsonWhitespace(string s, ref int i)
    {
        while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
    }

    private static void ParseJsonValue(string s, ref int i, int depth)
    {
        if (depth > 64) throw new FormatException("JSON 嵌套层数过深");
        SkipJsonWhitespace(s, ref i);
        if (i >= s.Length) throw new FormatException("JSON 意外结束");
        char ch = s[i];
        if (ch == '{')
        {
            i++;
            SkipJsonWhitespace(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return; }
            while (true)
            {
                SkipJsonWhitespace(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new FormatException("JSON 对象键必须是字符串");
                ParseJsonString(s, ref i);
                SkipJsonWhitespace(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("JSON 对象缺少冒号");
                i++;
                ParseJsonValue(s, ref i, depth + 1);
                SkipJsonWhitespace(s, ref i);
                if (i >= s.Length) throw new FormatException("JSON 对象未闭合");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return; }
                throw new FormatException("JSON 对象成员之间缺少逗号");
            }
        }
        if (ch == '[')
        {
            i++;
            SkipJsonWhitespace(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return; }
            while (true)
            {
                ParseJsonValue(s, ref i, depth + 1);
                SkipJsonWhitespace(s, ref i);
                if (i >= s.Length) throw new FormatException("JSON 数组未闭合");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return; }
                throw new FormatException("JSON 数组元素之间缺少逗号");
            }
        }
        if (ch == '"') { ParseJsonString(s, ref i); return; }
        if (ch == 't') { ExpectJsonLiteral(s, ref i, "true"); return; }
        if (ch == 'f') { ExpectJsonLiteral(s, ref i, "false"); return; }
        if (ch == 'n') { ExpectJsonLiteral(s, ref i, "null"); return; }
        if (ch == '-' || (ch >= '0' && ch <= '9')) { ParseJsonNumber(s, ref i); return; }
        throw new FormatException("JSON 值格式无效");
    }

    private static void ParseJsonString(string s, ref int i)
    {
        i++; // 跳过起始引号
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"') return;
            if (c == '\\')
            {
                if (i >= s.Length) throw new FormatException("JSON 字符串转义不完整");
                char e = s[i++];
                if (e == 'u')
                {
                    if (i + 4 > s.Length) throw new FormatException("JSON Unicode 转义不完整");
                    for (int k = 0; k < 4; k++)
                    {
                        char h = s[i + k];
                        bool hex = (h >= '0' && h <= '9') || (h >= 'a' && h <= 'f') || (h >= 'A' && h <= 'F');
                        if (!hex) throw new FormatException("JSON Unicode 转义无效");
                    }
                    i += 4;
                }
                else if (e != '"' && e != '\\' && e != '/' && e != 'b' && e != 'f' && e != 'n' && e != 'r' && e != 't')
                    throw new FormatException("JSON 字符串转义无效");
            }
            else if (c < 0x20) throw new FormatException("JSON 字符串包含未转义控制字符");
        }
        throw new FormatException("JSON 字符串未闭合");
    }

    private static void ParseJsonNumber(string s, ref int i)
    {
        if (s[i] == '-') i++;
        if (i >= s.Length) throw new FormatException("JSON 数字不完整");
        if (s[i] == '0') i++;
        else if (s[i] >= '1' && s[i] <= '9') { while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++; }
        else throw new FormatException("JSON 数字格式无效");
        if (i < s.Length && s[i] == '.')
        {
            i++;
            if (i >= s.Length || s[i] < '0' || s[i] > '9') throw new FormatException("JSON 小数格式无效");
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
        }
        if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
        {
            i++;
            if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
            if (i >= s.Length || s[i] < '0' || s[i] > '9') throw new FormatException("JSON 指数格式无效");
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
        }
    }

    private static void ExpectJsonLiteral(string s, ref int i, string literal)
    {
        if (i + literal.Length > s.Length || string.CompareOrdinal(s, i, literal, 0, literal.Length) != 0)
            throw new FormatException("JSON 字面量无效");
        i += literal.Length;
    }

    /// <summary>返回顶层键对应值在 JSON 文本中的起始下标；不存在返回 -1</summary>
    private static int FindTopLevelValueStart(string json, string key)
    {
        int depth = 0;
        bool inString = false, escape = false;
        string quotedKey = "\"" + key + "\"";
        for (int i = 0; i < json.Length; i++)
        {
            char ch = json[i];
            if (inString)
            {
                if (escape) escape = false;
                else if (ch == '\\') escape = true;
                else if (ch == '"') inString = false;
                continue;
            }
            if (ch == '"')
            {
                if (depth == 1 && i + quotedKey.Length <= json.Length &&
                    string.CompareOrdinal(json, i, quotedKey, 0, quotedKey.Length) == 0)
                {
                    int j = i + quotedKey.Length;
                    SkipJsonWhitespace(json, ref j);
                    if (j < json.Length && json[j] == ':')
                    {
                        j++;
                        SkipJsonWhitespace(json, ref j);
                        return j < json.Length ? j : -1;
                    }
                }
                inString = true;
                continue;
            }
            if (ch == '{' || ch == '[') depth++;
            else if (ch == '}' || ch == ']') depth--;
        }
        return -1;
    }

    private static string ParseString(string raw)
    {
        if (raw == "null") return "";
        if (raw.Length < 2 || raw[0] != '"' || raw[raw.Length - 1] != '"')
            throw new FormatException("字符串值无效");
        string inner = raw.Substring(1, raw.Length - 2);
        if (inner.IndexOf('\\') < 0) return inner;
        var sb = new StringBuilder(inner.Length);
        for (int i = 0; i < inner.Length; i++)
        {
            char c = inner[i];
            if (c != '\\' || i + 1 >= inner.Length) { sb.Append(c); continue; }
            char n = inner[++i];
            switch (n)
            {
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case 'u':
                    if (i + 4 < inner.Length && int.TryParse(inner.Substring(i + 1, 4), NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture, out int code))
                    {
                        sb.Append((char)code);
                        i += 4;
                    }
                    else sb.Append('u');
                    break;
                default: sb.Append(n); break;
            }
        }
        return sb.ToString();
    }

    private static T ParseEnum<T>(string raw, T fallback) where T : struct
    {
        if (raw == "null") return fallback;
        string s = ParseString(raw);
        if (!Enum.TryParse<T>(s, true, out T value) || !Enum.IsDefined(typeof(T), value))
            throw new FormatException("枚举值无效：" + s);
        return value;
    }

    private static DateTime ParseDateValue(string raw, DateTime fallback, DateTimeStyles styles)
    {
        if (raw == "null") return fallback;
        string s = ParseString(raw);
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, styles, out DateTime value))
            throw new FormatException("日期值无效：" + s);
        return value;
    }

    private static bool ParseBool(string raw, bool d)
    {
        if (raw == "null") return d;
        if (raw == "true") return true;
        if (raw == "false") return false;
        throw new FormatException("布尔值无效：" + raw);
    }

    private static int ParseInt(string raw, int d)
    {
        if (raw == "null") return d;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) return v;
        throw new FormatException("整数值无效：" + raw);
    }

    private static float ParseFloat(string raw, float d)
    {
        if (raw == "null") return d;
        if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return v;
        throw new FormatException("小数值无效：" + raw);
    }

    // 兼容 .NET Framework 的 Clamp 重载（替代…
    public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    public static decimal Clamp(decimal v, decimal min, decimal max) => v < min ? min : (v > max ? max : v);
}
