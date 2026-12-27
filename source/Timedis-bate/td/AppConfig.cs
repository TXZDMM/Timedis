using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Collections.Generic;

namespace Timedis;

/// <summary>位置预设：TL=左上 TR=右上 BL=左下 BR=右下 None=自定义坐标</summary>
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

// Beta 版扩展枚举
/// <summary>提醒拉出方向：侧边（原有左右） / 向上 / 向下</summary>
public enum NoticeDirection { Side, Up, Down }
/// <summary>避让优先角落</summary>
public enum AvoidCorner { TopRight, TopLeft, BottomRight, BottomLeft }

/// <summary>定时提醒规则</summary>
public class ClockRule
{
    public ClockDayMode DayMode { get; set; } = ClockDayMode.EveryDay;
    public DateTime SpecificDate { get; set; } = DateTime.Today;
    public int TimeMinutes { get; set; }
    public string Text { get; set; } = "上课啦";
    public int DisplaySeconds { get; set; } = 5;
    public ClockRepeatMode RepeatMode { get; set; } = ClockRepeatMode.Disabled;
    /// <summary>禁用前是「重复」还是「仅一次」；列表重新勾选启用时按此恢复</summary>
    public ClockRepeatMode EnabledRepeatMode { get; set; } = ClockRepeatMode.Repeat;
    public bool PlaySound { get; set; } = true;
    public DateTime LastTriggeredDate { get; set; } = DateTime.MinValue;

    // 提醒动效（每条提醒独立配置）
    public bool RepeatNotice { get; set; } = false;
    public int RepeatNoticeIntervalSeconds { get; set; } = 60;
    public bool CharByChar { get; set; } = false;
    public int CharStepMs { get; set; } = 120;
    public bool BannerScroll { get; set; } = false;
    public bool BannerRightToLeft { get; set; } = true;
    public int BannerSpeedMs { get; set; } = 60;
    public NoticeDirection NoticeDir { get; set; } = NoticeDirection.Side;
    public string CustomSoundFile { get; set; } = "";               // 自定义提示音(userdata 文件名)
    public bool CmdAfterNotice { get; set; } = false;
    public string CmdText { get; set; } = "";
    public bool CmdAsAdmin { get; set; } = false;
}

/// <summary>全部可持久化配置项</summary>
public class AppConfig
{
    // 时间显示
    public bool ShowSeconds { get; set; } = false;
    public bool Use24Hour { get; set; } = true;

    // 外观
    public int ThemeMode { get; set; } = (int)Timedis.ThemeMode.System;
    public string FontName { get; set; } = "Microsoft YaHei UI";
    public float FontSize { get; set; } = 48f;
    public bool FontBold { get; set; } = true;
    public int TextColorArgb { get; set; } = Color.White.ToArgb();
    public int OutlineColorArgb { get; set; } = Color.Black.ToArgb();
    public int OutlineWidth { get; set; } = 0;
    public int BgColorArgb { get; set; } = Color.Black.ToArgb();
    public int BgAlpha { get; set; } = 100;
    public int Opacity { get; set; } = 100;
    public int WindowScalePercent { get; set; } = 100;
    public int WindowWidth { get; set; } = 0;
    public int WindowHeight { get; set; } = 0;

    // 位置
    public PositionPreset Position { get; set; } = PositionPreset.None;
    /// <summary>未设置自定义坐标的哨兵；不能用 -1，因为多显示器位于主屏左侧/上方时坐标为负数</summary>
    public const int WindowCoordUnset = int.MinValue;
    public const int TileSizeMin = 8;
    public const int TileSizeMax = 400;
    public const int AvoidDelayMin = 1;
    public const int AvoidDelayMax = 60;
    public int WindowX { get; set; } = WindowCoordUnset;
    public int WindowY { get; set; } = WindowCoordUnset;
    public int ScreenIndex { get; set; } = 0;

    // 功能
    public bool Topmost { get; set; } = true;
    public bool MousePierce { get; set; } = false;
    public bool AutoStart { get; set; } = true;
    public bool ClockNoticeFromLeft { get; set; } = true;
    public bool NoticeMovesClock { get; set; } = false;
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
    public bool ShowWeekday { get; set; } = false;
    public bool AllowOffscreenText { get; set; } = false;
    public TextAlignMode ClockTextAlign { get; set; } = TextAlignMode.Left;
    public TextAlignMode DateTextAlign { get; set; } = TextAlignMode.Left;
    public TimeCalibrationMode TimeCalibration { get; set; } = TimeCalibrationMode.System;
    public string TimeServer { get; set; } = "https://cn.bing.com";
    public DateTime TemporaryDisabledUntil { get; set; } = DateTime.MinValue;
    public DateTime DisabledForDate { get; set; } = DateTime.MinValue;

    // Beta 版扩展 ===== 显示层级（事件驱动，只在前景窗口变化瞬间判断…
    public bool LayerFullscreen { get; set; } = false;
    public bool LayerVideo { get; set; } = false;
    public bool LayerClassroom { get; set; } = false;
    public bool AdaptiveWindowState { get; set; } = false;
    public AvoidCorner AvoidCornerMode { get; set; } = AvoidCorner.TopRight;
    public int AvoidOffset { get; set; } = 8;
    public bool HideInFullscreen { get; set; } = true;

    // 显示效果
    public bool WrapText { get; set; } = false;
    public int PlainBgWidth { get; set; } = 0;
    public int PlainBgHeight { get; set; } = 0;

    // 提醒动效
    public bool RepeatNotice { get; set; } = false;
    public int RepeatNoticeIntervalSeconds { get; set; } = 60;
    public string CustomSoundFile { get; set; } = "";                     // userdata 下文件名，空=内置
    public bool CharByChar { get; set; } = false;
    public int CharStepMs { get; set; } = 120;
    public bool BannerScroll { get; set; } = false;
    public bool BannerRightToLeft { get; set; } = true;
    public int BannerSpeedMs { get; set; } = 60;
    public NoticeDirection NoticeDir { get; set; } = NoticeDirection.Side;
    public bool CmdAfterNotice { get; set; } = false;
    public string CmdText { get; set; } = "";
    public bool CmdAsAdmin { get; set; } = false;

    // OLED 防烧屏：显示内容 ±1~2px 随机微偏移（LCD 无需开启…
    public bool PixelShiftEnabled { get; set; } = false;
    public int PixelShiftAmplitude { get; set; } = 1;
    public int PixelShiftIntervalSeconds { get; set; } = 60;
    public List<ClockRule> ClockRules { get; set; } = new();
    /// <summary>旧版全局动效是否已迁移到各条提醒（一次性迁移标记）</summary>
    public bool EffectsMigrated { get; set; } = false;
    /// <summary>userdata 目录：自定义提示音等用户素材（exe 同级）</summary>
    public static string UserDataDir => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "userdata");

    public Color TextColor => Color.FromArgb(TextColorArgb);

    public Color OutlineColor => Color.FromArgb(OutlineColorArgb);

    public Color BackgroundColor => Color.FromArgb((BgAlpha * 255 / 100) << 24 | (BgColorArgb & 0xFFFFFF));
}

/// <summary>配置读写：固定放在 exe 同级 data time-bate 目录（与标准版隔离，便携设计）</summary>
public static class ConfigStore
{
    private static readonly string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data time-bate");
    private static readonly string LegacySharedDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data time");
    private static readonly string LegacySharedFilePath = Path.Combine(LegacySharedDir, "set setting.json");
    private static readonly string FilePath = Path.Combine(Dir, "set setting.json");
    private static readonly string BackupPath = Path.Combine(Dir, "set setting.json.bak");
    private static readonly string LegacyClockPath = Path.Combine(Dir, "clock.json");
    private static readonly string LogFilePath = Path.Combine(Dir, "log.txt");

    private static readonly object _logLock = new object();
    private static bool _failureNotified;

    public static string DataDir => Dir;
    public static string ConfigPath => FilePath;
    public static string LogPath => LogFilePath;

    /// <summary>保存失败时触发一次（同一段失败期只通知一次），用于界面提示</summary>
    public static event Action<string>? SaveFailed;

    /// <summary>系统关机/注销期间抑制保存失败弹窗，避免在关机消息处理中阻塞系统</summary>
    public static bool SuppressSaveFailurePrompt { get; set; }

    /// <summary>目录是否可写（真实写一个探测文件再删除）</summary>
    public static bool ProbeWritable()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            string probe = Path.Combine(Dir, ".write_test_" + System.Diagnostics.Process.GetCurrentProcess().Id);
            File.WriteAllText(probe, "ok");
            string read = File.ReadAllText(probe);
            File.Delete(probe);
            return read == "ok";
        }
        catch
        {
            return false;
        }
    }

    public static AppConfig Load()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            try { Directory.CreateDirectory(AppConfig.UserDataDir); } catch { }
            if (!File.Exists(FilePath)) TryMigrateSharedConfig();
            if (File.Exists(FilePath))
            {
                try
                {
                    var cfg = JsonMini.DeserializeConfig(File.ReadAllText(FilePath));
                    MigrateLegacyClockFile(cfg);
                    return Sanitize(cfg);
                }
                catch (Exception ex)
                {
                    // 损坏隔离：先改名保全现场，再尝试用 .bak 恢复，最后才退回默认
                    // 同一秒内连续损坏（如快速重启）时文件名也不能撞车，否则第二份损坏现场会被新配置覆盖
                    string stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
                    string quarantine = FilePath + ".corrupt-" + stamp;
                    for (int n = 2; File.Exists(quarantine); n++) quarantine = FilePath + ".corrupt-" + stamp + "-" + n;
                    try
                    {
                        File.Move(FilePath, quarantine);
                        Log("配置文件损坏，已备份为 " + quarantine + "：" + ex.Message);
                    }
                    catch (Exception moveEx)
                    {
                        Log("配置文件损坏，且无法备份（" + moveEx.Message + "）：" + ex.Message);
                    }
                    var recovered = TryLoadBackup();
                    if (recovered != null)
                    {
                        try { Save(recovered); } catch { }
                        return Sanitize(recovered);
                    }
                    var freshCfg = new AppConfig();
                    try { Save(freshCfg); } catch { }
                    Log("配置无法恢复，已使用默认设置重新生成");
                    return freshCfg;
                }
            }
            // 主配置缺失但有旧版 clock.json：仍然尝试恢复提醒条目
            var legacy = new AppConfig();
            bool migrated = MigrateLegacyClockFile(legacy);
            if (migrated)
            {
                Save(legacy);
                return Sanitize(legacy);
            }
        }
        catch (Exception ex)
        {
            Log("读取配置失败，使用默认设置：" + ex.Message);
        }
        var fresh = new AppConfig();
        try { Save(fresh); } catch { /* 无权限等极端情况不阻塞启动 */ }
        return fresh;
    }

    /// <summary>旧版贝塔与标准版共用 data time：仅当旧配置确含贝塔字段时复制到独立目录，不修改旧目录</summary>
    private static void TryMigrateSharedConfig()
    {
        try
        {
            if (!File.Exists(LegacySharedFilePath)) return;
            string json = File.ReadAllText(LegacySharedFilePath);
            bool looksBeta = json.Contains("\"LayerFullscreen\"") || json.Contains("\"WrapText\"")
                || json.Contains("\"BannerScroll\"") || json.Contains("\"NoticeDir\"")
                || json.Contains("\"EffectsMigrated\"");
            if (!looksBeta) return;
            var migrated = JsonMini.DeserializeConfig(json);
            Save(migrated);
            Log("已从旧版共享目录迁移贝塔版配置到 data time-bate");
        }
        catch (Exception ex)
        {
            Log("旧版贝塔配置迁移失败：" + ex.Message);
        }
    }

    /// <summary>主配置损坏时尝试从 .bak 恢复；恢复失败返回 null</summary>
    private static AppConfig? TryLoadBackup()
    {
        try
        {
            if (!File.Exists(BackupPath)) return null;
            var cfg = JsonMini.DeserializeConfig(File.ReadAllText(BackupPath));
            Log("已从配置备份恢复：" + BackupPath);
            return cfg;
        }
        catch (Exception ex)
        {
            Log("配置备份也无法解析：" + ex.Message);
            return null;
        }
    }

    /// <summary>旧版把提醒单独写进 clock.json；这里一次性导入主配置并把旧文件改名留档</summary>
    private static bool MigrateLegacyClockFile(AppConfig cfg)
    {
        try
        {
            if (!File.Exists(LegacyClockPath)) return false;
            var legacy = JsonMini.DeserializeConfig(File.ReadAllText(LegacyClockPath));
            if (legacy.ClockRules.Count > 0) cfg.ClockRules = legacy.ClockRules;
            string archived = LegacyClockPath + ".bak";
            if (File.Exists(archived)) File.Delete(archived);
            File.Move(LegacyClockPath, archived);
            Log("已把旧版 clock.json 合并到配置，原文件改名备份为：" + archived);
            return true;
        }
        catch (Exception ex)
        {
            Log("迁移旧版 clock.json 失败：" + ex.Message);
            return false;
        }
    }

    /// <summary>原子保存：先写 tmp，再用 File.Replace 替换，避免…</summary>
    public static bool Save(AppConfig cfg)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            string json = JsonMini.SerializeConfig(cfg);
            string tmp = FilePath + ".tmp";
            using (var writer = new StreamWriter(tmp, false, new UTF8Encoding(false)))
            {
                writer.Write(json);
            }
            if (File.Exists(FilePath))
            {
                try { File.Replace(tmp, FilePath, BackupPath, true); }
                catch (IOException ex)
                {
                    // net48 没有 File.Move(overwrite) 重载，只能退回复制
                    Log("保存配置失败，已改为直接写入：" + ex.Message);
                    File.Copy(tmp, FilePath, true);
                    File.Delete(tmp);
                }
                catch (PlatformNotSupportedException ex)
                {
                    Log("当前磁盘不支持安全替换，已改为直接写入：" + ex.Message);
                    File.Copy(tmp, FilePath, true);
                    File.Delete(tmp);
                }
            }
            else
            {
                File.Move(tmp, FilePath);
            }
            _failureNotified = false;
            return true;
        }
        catch (Exception ex)
        {
            if (!_failureNotified && !SuppressSaveFailurePrompt)
            {
                _failureNotified = true;
                try { SaveFailed?.Invoke(ex.Message); } catch { }
            }
            return false;
        }
    }

    /// <summary>日志超过 256KB 时改名留档重新开始，避免整表读写丢记录</summary>
    private const long MaxLogBytes = 256 * 1024;

    public static void Log(string message)
    {
        try
        {
            lock (_logLock)
            {
                Directory.CreateDirectory(Dir);
                RotateLogIfNeeded();
                File.AppendAllText(LogFilePath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine);
            }
        }
        catch { }
    }

    private static void RotateLogIfNeeded()
    {
        try
        {
            if (!File.Exists(LogFilePath)) return;
            if (new FileInfo(LogFilePath).Length < MaxLogBytes) return;
            string old = Path.Combine(Dir, "log.old.txt");
            if (File.Exists(old)) File.Delete(old);
            File.Move(LogFilePath, old);
        }
        catch { }
    }

    private static AppConfig Sanitize(AppConfig c)
    {
        // 旧默认坐标为 (-1,-1)；保留真正位于负坐标副屏的自定义坐标，只迁移旧哨兵
        if (c.Position == PositionPreset.None && c.WindowX == -1 && c.WindowY == -1)
        {
            c.WindowX = AppConfig.WindowCoordUnset; c.WindowY = AppConfig.WindowCoordUnset;
        }
        if (float.IsNaN(c.FontSize) || float.IsInfinity(c.FontSize)) c.FontSize = 48f;
        c.FontSize = JsonMini.Clamp(c.FontSize, 12f, 288f);
        c.OutlineWidth = JsonMini.Clamp(c.OutlineWidth, 0, 12);
        c.Opacity = JsonMini.Clamp(c.Opacity, 10, 100);
        c.BgAlpha = JsonMini.Clamp(c.BgAlpha, 0, 100);
        c.WindowScalePercent = JsonMini.Clamp(c.WindowScalePercent, 50, 300);
        c.WindowWidth = JsonMini.Clamp(c.WindowWidth, 0, 4000);
        c.WindowHeight = JsonMini.Clamp(c.WindowHeight, 0, 4000);
        c.PlainBgWidth = JsonMini.Clamp(c.PlainBgWidth, 0, 3000);
        c.PlainBgHeight = JsonMini.Clamp(c.PlainBgHeight, 0, 3000);
        c.AvoidOffset = JsonMini.Clamp(c.AvoidOffset, 0, 240);
        if (c.WindowX != AppConfig.WindowCoordUnset) c.WindowX = JsonMini.Clamp(c.WindowX, -32000, 32000);
        if (c.WindowY != AppConfig.WindowCoordUnset) c.WindowY = JsonMini.Clamp(c.WindowY, -32000, 32000);
        c.PixelShiftAmplitude = JsonMini.Clamp(c.PixelShiftAmplitude, 1, 2);
        c.PixelShiftIntervalSeconds = JsonMini.Clamp(c.PixelShiftIntervalSeconds, 20, 300);
        c.ClockRules ??= new List<ClockRule>();
        c.ClockRules.RemoveAll(r => r == null);
        // 一次性迁移：旧版全局动效配置下沉到各条提醒
        if (!c.EffectsMigrated)
        {
            bool cfgHasEffects = c.RepeatNotice || c.CharByChar || c.BannerScroll
                || c.CmdAfterNotice || (c.CmdText ?? "").Trim().Length > 0;
            if (cfgHasEffects)
            {
                foreach (var rule in c.ClockRules)
                {
                    bool ruleHasEffects = rule.RepeatNotice || rule.CharByChar || rule.BannerScroll
                        || rule.CmdAfterNotice || (rule.CmdText ?? "").Trim().Length > 0;
                    if (ruleHasEffects) continue;
                    rule.RepeatNotice = c.RepeatNotice;
                    rule.RepeatNoticeIntervalSeconds = c.RepeatNoticeIntervalSeconds;
                    rule.CharByChar = c.CharByChar;
                    rule.CharStepMs = c.CharStepMs;
                    rule.BannerScroll = c.BannerScroll;
                    rule.BannerRightToLeft = c.BannerRightToLeft;
                    rule.BannerSpeedMs = c.BannerSpeedMs;
                    rule.NoticeDir = c.NoticeDir;
                    rule.CustomSoundFile = c.CustomSoundFile ?? "";
                    rule.CmdAfterNotice = c.CmdAfterNotice;
                    rule.CmdText = c.CmdText ?? "";
                    rule.CmdAsAdmin = c.CmdAsAdmin;
                }
            }
            c.EffectsMigrated = true;
        }
        foreach (var rule in c.ClockRules)
        {
            if (!Enum.IsDefined(typeof(ClockDayMode), rule.DayMode)) rule.DayMode = ClockDayMode.EveryDay;
            if (!Enum.IsDefined(typeof(ClockRepeatMode), rule.RepeatMode)) rule.RepeatMode = ClockRepeatMode.Disabled;
            if (!Enum.IsDefined(typeof(ClockRepeatMode), rule.EnabledRepeatMode) || rule.EnabledRepeatMode == ClockRepeatMode.Disabled)
                rule.EnabledRepeatMode = ClockRepeatMode.Repeat;
            else if (rule.RepeatMode != ClockRepeatMode.Disabled)
                rule.EnabledRepeatMode = rule.RepeatMode;
            rule.TimeMinutes = JsonMini.Clamp(rule.TimeMinutes, 0, 1439);
            // 显示时长下限 1 秒：0 秒的提醒等于永不显示，旧配置一并纠正
            rule.DisplaySeconds = JsonMini.Clamp(rule.DisplaySeconds, 1, 3600);
            if (string.IsNullOrEmpty(rule.Text)) rule.Text = "提醒";
            if (rule.Text.Length > 32767) rule.Text = rule.Text.Substring(0, 32767);
            rule.RepeatNoticeIntervalSeconds = JsonMini.Clamp(rule.RepeatNoticeIntervalSeconds, 1, 3600);
            rule.CharStepMs = JsonMini.Clamp(rule.CharStepMs, 20, 1000);
            rule.BannerSpeedMs = JsonMini.Clamp(rule.BannerSpeedMs, 16, 500);
            if (!Enum.IsDefined(typeof(NoticeDirection), rule.NoticeDir)) rule.NoticeDir = NoticeDirection.Side;
            rule.CustomSoundFile ??= "";
            rule.CmdText ??= "";
        }
        c.MouseAvoidanceDelaySeconds = JsonMini.Clamp(c.MouseAvoidanceDelaySeconds, AppConfig.AvoidDelayMin, AppConfig.AvoidDelayMax);
        c.MouseAvoidanceTileSize = JsonMini.Clamp(c.MouseAvoidanceTileSize, AppConfig.TileSizeMin, AppConfig.TileSizeMax);
        if (c.MousePierce && c.MouseAvoidance)
        {
            // 穿透与躲避互斥：加载时纠正旧配置，并留下可见记录
            c.MouseAvoidance = false;
            Log("配置冲突：鼠标穿透与躲避不能同时开启，已关闭鼠标躲避");
        }
        if (!Enum.IsDefined(typeof(PositionPreset), c.Position)) c.Position = PositionPreset.None;
        if (!Enum.IsDefined(typeof(TextAlignMode), c.ClockTextAlign)) c.ClockTextAlign = TextAlignMode.Left;
        if (!Enum.IsDefined(typeof(TextAlignMode), c.DateTextAlign)) c.DateTextAlign = TextAlignMode.Left;
        if (!Enum.IsDefined(typeof(AvoidCorner), c.AvoidCornerMode)) c.AvoidCornerMode = AvoidCorner.TopRight;
        if (!Enum.IsDefined(typeof(TimeCalibrationMode), c.TimeCalibration)) c.TimeCalibration = TimeCalibrationMode.System;
        c.ThemeMode = JsonMini.Clamp(c.ThemeMode, 0, 2);
        if (!Enum.IsDefined(typeof(DatePosition), c.DatePosition)) c.DatePosition = DatePosition.Right;
        if (c.ScreenIndex < 0) c.ScreenIndex = 0;
        if (string.IsNullOrWhiteSpace(c.FontName)) c.FontName = "Microsoft YaHei UI";
        if (string.IsNullOrWhiteSpace(c.TimeServer)) c.TimeServer = "https://cn.bing.com";
        // 清掉已经过期的临时暂停/当天关闭记录，避免旧时间在时间校准偏移下继续干扰提醒
        if (c.TemporaryDisabledUntil != DateTime.MinValue && c.TemporaryDisabledUntil <= DateTime.Now)
            c.TemporaryDisabledUntil = DateTime.MinValue;
        if (c.DisabledForDate != DateTime.MinValue && c.DisabledForDate.Date < DateTime.Today)
            c.DisabledForDate = DateTime.MinValue;
        return c;
    }
}
