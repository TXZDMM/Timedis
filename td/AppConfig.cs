using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;

namespace Timedis;

/// <summary>位置预设：TL=左上 TR=右上 BL=左下 BR=右下 None=自定义坐标。</summary>
public enum PositionPreset
{
    None,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

public enum ClockDayMode { EveryDay, Weekdays, SpecificDate }
public enum ClockRepeatMode { Repeat, Once, Disabled }
public enum TimeCalibrationMode { System, DefaultServer, CustomServer }
public enum DatePosition { Left, Right, Top, Bottom }
public enum TextAlignMode { Left, Center, Right }

/// <summary>定时提醒规则。</summary>
public class ClockRule
{
    public ClockDayMode DayMode { get; set; } = ClockDayMode.EveryDay;
    public DateTime SpecificDate { get; set; } = DateTime.Today;
    public int TimeMinutes { get; set; }
    public string Text { get; set; } = "上课啦";
    public int TextColorArgb { get; set; } = Color.Red.ToArgb();
    public int DisplaySeconds { get; set; } = 5;
    public ClockRepeatMode RepeatMode { get; set; } = ClockRepeatMode.Disabled;
    public bool PlaySound { get; set; } = true;
    public DateTime LastTriggeredDate { get; set; } = DateTime.MinValue;
}

/// <summary>全部可持久化配置项。所有字段带默认值，配置损坏时回退默认。</summary>
public class AppConfig
{
    // 时间显示
    public bool ShowSeconds { get; set; } = false;      // 默认不显示秒（低干扰）
    public bool Use24Hour { get; set; } = true;         // 默认 24 小时制

    // 外观
    public string FontName { get; set; } = "Microsoft YaHei UI";
    public float FontSize { get; set; } = 48f;
    public bool FontBold { get; set; } = true;          // 默认粗体（投影清晰）
    public int TextColorArgb { get; set; } = Color.White.ToArgb();
    public int OutlineColorArgb { get; set; } = Color.Black.ToArgb();
    public int OutlineWidth { get; set; } = 0;          // 默认无描边
    public int BgColorArgb { get; set; } = Color.Black.ToArgb(); // 默认黑色背景
    public int BgAlpha { get; set; } = 100;             // 背景不透明度 0-100
    public int Opacity { get; set; } = 100;             // 窗口整体透明度 10-100
    public int WindowScalePercent { get; set; } = 100;  // 窗口缩放 50-300
    public int WindowWidth { get; set; } = 0;           // 0=自适应
    public int WindowHeight { get; set; } = 0;          // 0=自适应

    // 位置
    public PositionPreset Position { get; set; } = PositionPreset.None; // 默认自定义（右上角偏内，见 ApplyPosition）
    public int WindowX { get; set; } = -1;              // 屏幕工作区坐标（-1=未设置）
    public int WindowY { get; set; } = -1;
    public int ScreenIndex { get; set; } = 0;           // 多显示器选择

    // 功能
    public bool Topmost { get; set; } = true;
    public bool MousePierce { get; set; } = false;      // 首次（无配置文件）默认不穿透，便于鼠标操作
    public bool AutoStart { get; set; } = true;         // 默认开机自启
    public bool ClockNoticeFromLeft { get; set; } = true;
    public bool NoticeMovesClock { get; set; } = false;   // 提醒面板拉出时是否连时钟窗口一起移动（默认不动时钟）
    public bool MouseAvoidance { get; set; } = false;
    public int MouseAvoidanceDelaySeconds { get; set; } = 4;
    public int MouseAvoidanceTileSize { get; set; } = 56;
    public bool AllowMultipleInstances { get; set; } = false;
    public bool ShowAmPm { get; set; } = false;
    public bool ShowDate { get; set; } = false;
    public DatePosition DatePosition { get; set; } = DatePosition.Right;
    public bool ShowYear { get; set; } = true;
    public bool ShowMonth { get; set; } = true;
    public bool ShowDay { get; set; } = true;
    public bool AllowOffscreenText { get; set; } = false;
    public TextAlignMode ClockTextAlign { get; set; } = TextAlignMode.Left;   // 时钟文字对齐
    public TextAlignMode DateTextAlign { get; set; } = TextAlignMode.Left;    // 年月日文字对齐
    public TimeCalibrationMode TimeCalibration { get; set; } = TimeCalibrationMode.System;
    public string TimeServer { get; set; } = "time.windows.com";
    public DateTime TemporaryDisabledUntil { get; set; } = DateTime.MinValue;
    public DateTime DisabledForDate { get; set; } = DateTime.MinValue;
    public List<ClockRule> ClockRules { get; set; } = new();

    public Color TextColor => Color.FromArgb(TextColorArgb);

    public Color OutlineColor => Color.FromArgb(OutlineColorArgb);

    public Color BackgroundColor => Color.FromArgb((BgAlpha * 255 / 100) << 24 | (BgColorArgb & 0xFFFFFF));
}

/// <summary>配置读写：%LOCALAPPDATA%\timedis\config.json，实时写入 + 损坏容错。</summary>
public static class ConfigStore
{
    private static readonly string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data time");
    private static readonly string FilePath = Path.Combine(Dir, "set setting.json");
    private static readonly string ClockFilePath = Path.Combine(Dir, "clock.json");
    private static readonly string LogFilePath = Path.Combine(Dir, "log.txt");

    public static string ConfigPath => FilePath;
    public static string LogPath => LogFilePath;

    public static AppConfig Load()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                var cfg = JsonMini.DeserializeConfig(json);
                if (File.Exists(ClockFilePath))
                {
                    var clocks = JsonMini.DeserializeConfig(File.ReadAllText(ClockFilePath));
                    cfg.ClockRules = clocks.ClockRules;
                }
                return Sanitize(cfg);
            }
        }
        catch
        {
            // 配置文件损坏：忽略，走默认配置并重新生成
        }
        var fresh = new AppConfig();
        try { Save(fresh); } catch { /* 无权限等极端情况不阻塞启动 */ }
        return fresh;
    }

    public static void Save(AppConfig cfg)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            string json = JsonMini.SerializeConfig(cfg);
            // 先写临时文件再替换，避免断电/崩溃产生半截 JSON
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
            File.WriteAllText(ClockFilePath, JsonMini.SerializeClockRules(cfg.ClockRules));
        }
        catch
        {
            // 配置写入失败不阻断程序运行（例如 %LOCALAPPDATA% 被限制）
        }
    }

    /// <summary>日志超过 512KB 时只保留最近 400 行，避免 log.txt 无限增长。</summary>
    private const long MaxLogBytes = 512 * 1024;

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            RotateLogIfNeeded();
            File.AppendAllText(LogFilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine);
        }
        catch { }
    }

    private static void RotateLogIfNeeded()
    {
        try
        {
            if (!File.Exists(LogFilePath)) return;
            if (new FileInfo(LogFilePath).Length < MaxLogBytes) return;
            string[] lines = File.ReadAllLines(LogFilePath);
            int keep = Math.Min(lines.Length, 400);
            var buffer = new List<string>(keep + 1)
            {
                "==== 日志超过 512KB，已截断旧记录 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====",
            };
            for (int i = lines.Length - keep; i < lines.Length; i++) buffer.Add(lines[i]);
            File.WriteAllLines(LogFilePath, buffer);
        }
        catch { }
    }

    private static AppConfig Sanitize(AppConfig c)
    {
        c.FontSize = JsonMini.Clamp(c.FontSize, 12f, 288f);
        c.OutlineWidth = JsonMini.Clamp(c.OutlineWidth, 0, 12);
        c.Opacity = JsonMini.Clamp(c.Opacity, 10, 100);
        c.BgAlpha = JsonMini.Clamp(c.BgAlpha, 0, 100);
        c.WindowScalePercent = JsonMini.Clamp(c.WindowScalePercent, 50, 300);
        c.WindowWidth = Math.Max(0, c.WindowWidth);
        c.WindowHeight = Math.Max(0, c.WindowHeight);
        c.ClockRules ??= new List<ClockRule>();
        foreach (var rule in c.ClockRules)
        {
            rule.TimeMinutes = JsonMini.Clamp(rule.TimeMinutes, 0, 1439);
            rule.DisplaySeconds = JsonMini.Clamp(rule.DisplaySeconds, 0, 60);
            if (string.IsNullOrEmpty(rule.Text)) rule.Text = "提醒";
        }
        c.MouseAvoidanceDelaySeconds = JsonMini.Clamp(c.MouseAvoidanceDelaySeconds, 3, 5);
        c.MouseAvoidanceTileSize = JsonMini.Clamp(c.MouseAvoidanceTileSize, 28, 140);
        if (c.MousePierce && c.MouseAvoidance) c.MouseAvoidance = false;
        if (!Enum.IsDefined(typeof(TimeCalibrationMode), c.TimeCalibration)) c.TimeCalibration = TimeCalibrationMode.System;
        if (!Enum.IsDefined(typeof(DatePosition), c.DatePosition)) c.DatePosition = DatePosition.Right;
        if (c.ScreenIndex < 0) c.ScreenIndex = 0;
        if (string.IsNullOrWhiteSpace(c.FontName)) c.FontName = "Microsoft YaHei UI";
        if (string.IsNullOrWhiteSpace(c.TimeServer)) c.TimeServer = "time.windows.com";
        return c;
    }
}
