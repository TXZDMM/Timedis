using System;
using System.Drawing;
using System.IO;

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
    public int OutlineWidth { get; set; } = 2;          // 2px 黑色描边
    public int BgColorArgb { get; set; } = 0;           // 背景填充色（默认透明）
    public int BgAlpha { get; set; } = 0;               // 背景不透明度 0-100
    public int Opacity { get; set; } = 100;             // 窗口整体透明度 10-100
    public int WindowScalePercent { get; set; } = 100;  // 窗口缩放 50-300
    public int WindowWidth { get; set; } = 0;           // 0=自适应
    public int WindowHeight { get; set; } = 0;          // 0=自适应

    // 位置
    public PositionPreset Position { get; set; } = PositionPreset.TopRight; // 默认右上
    public int WindowX { get; set; } = -1;              // 屏幕工作区坐标（-1=未设置）
    public int WindowY { get; set; } = -1;
    public int ScreenIndex { get; set; } = 0;           // 多显示器选择

    // 功能
    public bool Topmost { get; set; } = true;
    public bool MousePierce { get; set; } = false;      // 首次（无配置文件）默认不穿透，便于鼠标操作
    public bool AutoStart { get; set; } = false;

    public Color TextColor => Color.FromArgb(TextColorArgb);

    public Color OutlineColor => Color.FromArgb(OutlineColorArgb);

    public Color BackgroundColor => Color.FromArgb((BgAlpha * 255 / 100) << 24 | (BgColorArgb & 0xFFFFFF));
}

/// <summary>配置读写：%LOCALAPPDATA%\timedis\config.json，实时写入 + 损坏容错。</summary>
public static class ConfigStore
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "timedis");

    private static readonly string FilePath = Path.Combine(Dir, "config.json");

    public static string ConfigPath => FilePath;

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                var cfg = JsonMini.DeserializeConfig(json);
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
        }
        catch
        {
            // 配置写入失败不阻断程序运行（例如 %LOCALAPPDATA% 被限制）
        }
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
        if (c.ScreenIndex < 0) c.ScreenIndex = 0;
        if (string.IsNullOrWhiteSpace(c.FontName)) c.FontName = "Microsoft YaHei UI";
        return c;
    }
}
