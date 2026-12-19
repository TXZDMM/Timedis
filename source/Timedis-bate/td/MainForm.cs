using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Timedis;

/// <summary>主时钟窗体：无边框、无任务栏图标、分层窗口透明渲染、左右键穿透、防误关</summary>
public class MainForm : Form
{
    private const int SnapDistance = 20;
    private const int CornerMargin = 10;
    private const int DateGap = 2;
    private const int DateHorizontalGap = 8;
    private const float DateFontScale = 0.55f;
    private const string DefaultCalibrationServer = "https://cn.bing.com";
    private const int CalibrationOkInterval = 30 * 60 * 1000;
    private const int CalibrationRetryInterval = 10 * 60 * 1000;
    private const int MissedGraceMinutes = 10;
    private static readonly uint CmdMsg = Native.RegisterWindowMessage(CommandClient.CmdMessageName);

    private readonly AppConfig _cfg;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Bitmap _measureBitmap = new(1, 1);
    private readonly Graphics _measureGfx;

    private Bitmap? _buffer;
    private Font _font = null!;
    private Font _dateFont = null!;
    private Font _noticeFont = null!;
    private bool _noticeFontOwned = true;
    private int _pad = 8;
    private string _lastText = "";
    private bool _forceRedraw = true;
    private bool _exiting;
    private bool _dragging;
    private Point _dragOffset;
    private SettingsForm? _settingsForm;
    private ClockRule? _activeClockRule;
    private readonly Queue<ClockRule> _pendingRules = new();
    private DateTime _noticeUntil;
    private int _noticeBaseWidth;
    private int _noticePanelWidth;
    private float _noticeProgress;
    private bool _noticeClosing;
    /// <summary>本次提醒是「测试」触发：不执行 CMD、不参与循环重播</summary>
    private bool _noticeIsTest;
    private bool _noticeFromLeft;
    private int _noticeClockOffset;
    private Point _baseLocation;
    private bool _avoidCanvasActive;
    private bool _avoidCompact;
    private bool _avoidRearmPending;
    private bool _pauseHidden;
    private bool _pauseTestVisible;
    private ToolStripMenuItem? _resumeItem;
    private bool _avoidUnfolding;
    private float _avoidProgress;
    private DateTime _lastTopmostProbeAt = DateTime.MinValue;
    private int _avoidBaseWidth;
    private int _avoidBaseHeight;
    private int _avoidTileSize;
    private int _avoidSourceX;
    private int _avoidSourceY;
    private int _avoidTileX;
    private int _avoidTileY;
    private Point _avoidTileScreenLocation;
    private DateTime _avoidHideAfter;
    private int _noticeBaseHeight;
    private bool _resizeDeferred;
    private IntPtr _screenDc;
    private IntPtr _memDc;
    private readonly System.Windows.Forms.Timer _motionTimer;
    private readonly System.Windows.Forms.Timer _calibrationTimer;
    private readonly System.Windows.Forms.Timer _pixelShiftTimer;
    private readonly Random _shiftRandom = new Random(Guid.NewGuid().GetHashCode());
    private int _shiftX;
    private int _shiftY;
    private Color _noticeTextColor;
    private TimeSpan _clockOffset = TimeSpan.Zero;
    private bool _calibrationInProgress;
    private int _calibrationSeq;
    private string _calibrationRequestKey = "";
    private bool _calibrationMismatchLogged;
    private string _calibrationStatus = "未校准";
    private readonly EventHandler _displayChangedHandler;
    private readonly System.Windows.Forms.Timer _watchTimer;
    private readonly Microsoft.Win32.PowerModeChangedEventHandler _powerHandler;
    private readonly EventHandler _timeChangedHandler;
    private DateTime _lastTickAt = DateTime.MinValue;
    private DateTime _lastRenderErrorAt = DateTime.MinValue;
    // Beta 版扩展状态
    private IntPtr _winEventHook;
    private readonly Native.WinEventProc _winEventProc;
    private Rectangle _layerSavedBounds = Rectangle.Empty;
    private int _layerSavedScreenIndex;
    private bool _layerAvoided;
    private bool _layerRaised;
    private bool _pendingLayerEval;
    private NoticeDirection _noticeDir = NoticeDirection.Side;
    private int _noticePanelHeight;
    private List<string> _noticeWrappedLines = new();
    private List<float> _noticeLineWidths = new();
    private int _noticeClockOffsetY;
    private DateTime _repeatNoticeAt = DateTime.MinValue;
    /// <summary>本次重播是否来自「测试」以及测试剩余的循环次数（测试最多循环 3 次…</summary>
    private bool _repeatIsTest;
    private int _testRepeatLeft;
    private DateTime _lastBannerTick = DateTime.MinValue;
    private Rectangle _plainSavedBounds = Rectangle.Empty;
    private readonly System.Windows.Forms.Timer _reassertTimer;
    private bool _layerFullscreenActive;
    private bool _layerHidden;
    private DateTime _lastTopmostRaiseAt = DateTime.MinValue;
    /// <summary>因独占全屏而隐藏期间到点提醒：临时显示，提醒结束再隐藏</summary>
    private bool _hiddenForNotice;
    private ClockRule? _lastRule;
    private int _bannerTextWidth;
    private int _bannerBandHeight;
    private Rectangle _bannerBandRect;
    private BannerWindow? _bannerWindow;
    private bool _bannerBandAbove;

    public MainForm() : this(ConfigStore.Load()) { }

    public MainForm(AppConfig cfg)
    {
        _cfg = cfg;
        _measureGfx = Graphics.FromImage(_measureBitmap);

        Text = CommandClient.WindowTitle;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = _cfg.Topmost;
        DoubleBuffered = false;

        // 开机自启一致性校验：配置与注册表/快捷方式状态对齐
        VerifyAutoStart();

        RebuildFont();
        RecalcSize();

        _timer = new System.Windows.Forms.Timer { Interval = 500 };
        _timer.Tick += (s, e) =>
        {
            DateTime now = DateTime.Now;
            DateTime prev = _lastTickAt;
            _lastTickAt = now;
            // 断档自愈：睡眠/消息泵卡住后，下一次唤醒常常已过去几十秒，画面会停在旧时间
            if (prev != DateTime.MinValue && (now - prev).TotalMilliseconds > Math.Max(3000, _timer.Interval * 3))
            {
                _forceRedraw = true;
                UpdateTickInterval();
                ConfigStore.Log("刷新延迟 " + (int)(now - prev).TotalSeconds + " 秒，已重新刷新");
            }
            CheckClockRules(); CheckRepeatNotice(); RenderFrame(); PeriodicTopmostCheck(); AlignTickToBoundary();
        };
        // 30fps 足够顺滑，CPU/GPU 占用比 60fps 明显更低
        _motionTimer = new System.Windows.Forms.Timer { Interval = 33 };
        _motionTimer.Tick += (s, e) => AnimateOverlays();
        _calibrationTimer = new System.Windows.Forms.Timer { Interval = CalibrationOkInterval };
        _calibrationTimer.Tick += (s, e) => RefreshTimeCalibration();
        // 插拔投影仪/改分辨率后重新校验屏幕与坐标，避免窗口落在已消失的屏幕上
        _displayChangedHandler = (s, e) => { try { BeginInvoke((Action)HandleDisplayChanged); } catch { } };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += _displayChangedHandler;
        // 睡眠唤醒 / 系统时间被校正：立即重画并对齐下一次唤醒…
        _powerHandler = (object? s, Microsoft.Win32.PowerModeChangedEventArgs e) => { try { BeginInvoke((Action)(() => { _forceRedraw = true; UpdateTickInterval(); RenderFrame(); EnsureTopmost(); })); } catch { } };
        Microsoft.Win32.SystemEvents.PowerModeChanged += _powerHandler;
        _timeChangedHandler = (object? s, EventArgs e) => { try { BeginInvoke((Action)(() => { _forceRedraw = true; UpdateTickInterval(); RenderFrame(); })); } catch { } };
        Microsoft.Win32.SystemEvents.TimeChanged += _timeChangedHandler;
        _watchTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _watchTimer.Tick += (s, e) => ClockWatchdog();
        _watchTimer.Start();
        // OLED 防烧屏：低频（默认 60 秒）微偏移，不参与任何轮询…
        _reassertTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _reassertTimer.Tick += (s, e) => ReassertLayering();
        _pixelShiftTimer = new System.Windows.Forms.Timer { Interval = JsonMini.Clamp(_cfg.PixelShiftIntervalSeconds, 20, 300) * 1000 };
        _pixelShiftTimer.Tick += (s, e) => UpdatePixelShift();
        ApplyPixelShiftSettings();
        // 显示层级：只用窗口状态事件（前台切换/最小化恢复）触发判断，不扫进程、不轮询
        _winEventProc = OnForegroundChanged;
        if (NeedsLayerHooks)
        {
            _winEventHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero, _winEventProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        }
        UpdateTickInterval();
    }

    public AppConfig Config => _cfg;

    /// <summary>最近一次时间校准结果（设置页展示，失败时用户可见）</summary>
    public string CalibrationStatus => _calibrationStatus;

    /// <summary>显示秒数时对齐整秒刷新；不显示秒时只在分钟边界醒一次，空闲期几乎零占用</summary>
    private void UpdateTickInterval() => AlignTickToBoundary();

    /// <summary>把下一次唤醒对齐到「显示时间」的下一个整秒/分钟边界，避免轮询空转与随机相位滞后</summary>
    private void AlignTickToBoundary()
    {
        // 提醒显示/收回期间需要秒级精度判断结束时刻，不能按分钟休眠
        if (_activeClockRule != null || _noticeClosing || _pendingRules.Count > 0) { _timer.Interval = 250; return; }
        DateTime display = GetDisplayNow();
        int remain = _cfg.ShowSeconds
            ? 1000 - display.Millisecond + 25
            : 60000 - (display.Second * 1000 + display.Millisecond) + 30;
        // 「循环拉出」的间隔可能只有几秒，不能被整秒/分钟对齐拖到下一次对齐点
        if (_repeatNoticeAt != DateTime.MinValue)
        {
            int repeatMs = (int)(_repeatNoticeAt - DateTime.Now).TotalMilliseconds + 15;
            if (repeatMs < remain) remain = Math.Max(50, repeatMs);
        }
        _timer.Interval = JsonMini.Clamp(remain, 50, _cfg.ShowSeconds ? 1030 : 60000);
    }

    // 创建与销毁

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // 工具窗口：不显示在任务栏与 Alt+Tab
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // 旧配置可能把负坐标副屏位置与 ScreenIndex=0 一起保存：启动时按坐标反推所属屏幕，不影响设置页手动切换屏幕
        if (_cfg.Position == PositionPreset.None
            && _cfg.WindowX != AppConfig.WindowCoordUnset
            && _cfg.WindowY != AppConfig.WindowCoordUnset)
            SyncScreenIndex(new Point(_cfg.WindowX, _cfg.WindowY), Size);
        ApplyPosition(false);
        ApplyTopmost(_cfg.Topmost, save: false, log: false);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        EnsureLayered();
        RenderFrame();
        UpdatePierceStyle();
        UpdateMotionTimer();
        if (_cfg.TemporaryDisabledUntil > DateTime.Now) StartPauseHide();
        UpdateTrayIcon();
        UpdateTrayText();
        RefreshTimeCalibration();
        if (_cfg.TimeCalibration != TimeCalibrationMode.System) _calibrationTimer.Start();
        _timer.Start();
        if (NeedsLayerHooks) EvaluateLayering();
    }

    /// <summary>为窗口添加 WS_EX_LAYERED 扩展样式…</summary>
    private void EnsureLayered()
    {
        if (!IsHandleCreated) return;
        int style = Native.GetWindowLongEx(Handle);
        if ((style & Native.WS_EX_LAYERED) == 0)
        {
            style |= Native.WS_EX_LAYERED;
            Native.SetWindowLongEx(Handle, style);
            Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER |
                Native.SWP_FRAMECHANGED | Native.SWP_NOACTIVATE);
        }
    }

    private bool _sessionEnding;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // 防误关：只有主动退出或系统关机/注销时才允许真正关闭
        if (!_exiting && !_sessionEnding
                      && e.CloseReason != CloseReason.WindowsShutDown
                      && e.CloseReason != CloseReason.ApplicationExitCall)
        {
            e.Cancel = true;
            ConfigStore.Log("已取消关闭窗口：" + e.CloseReason);
            return;
        }
        _exiting = true;
        base.OnFormClosing(e);
    }

    private bool HasLayerOptions =>
        _cfg.LayerFullscreen || _cfg.LayerVideo || _cfg.LayerClassroom || _cfg.AdaptiveWindowState;

    private bool NeedsLayerHooks => HasLayerOptions || _cfg.HideInFullscreen;

    /// <summary>设置页修改层级选项后重新挂/摘事件钩子（不常驻轮询；单独勾选独占全屏隐藏时也需要钩子）</summary>
    public void ApplyLayerSettings()
    {
        bool need = NeedsLayerHooks;
        if (need && _winEventHook == IntPtr.Zero)
        {
            _winEventHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero, _winEventProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        }
        if (!need)
        {
            if (_winEventHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(_winEventHook);
                _winEventHook = IntPtr.Zero;
            }
            _reassertTimer.Stop();
            // 提醒播放期间不能直接恢复/移动窗口，等提醒结束后再结束全屏会话
            if (_activeClockRule != null || _noticeClosing) _pendingLayerEval = true;
            else EndFullscreenSession();
            return;
        }
        EvaluateLayering();
    }

    /// <summary>设置页修改提醒动效后重新采样（不影响正在播放的提醒）</summary>
    public void ApplyNoticeSettings()
    {
        _forceRedraw = true;
        RenderFrame();
    }

    // Beta：显示层级（全屏 / 视频 / 电子教室 + 窗口状态自适应）

    private void OnForegroundChanged(IntPtr hook, int eventId, IntPtr hwnd, int objectId, int child,
        uint thread, uint time)
    {
        try { BeginInvoke((Action)EvaluateLayering); } catch { }
    }

    /// <summary>前景窗口变化瞬间判断一次：先尝试置顶，再用 WindowFromPoint…</summary>
    private void EvaluateLayering()
    {
        if (IsDisposed || _pauseHidden) return;
        // 提醒播放中不改位置/可见性/屏幕索引；结束后再按最新前景窗口重新评估一次
        if (_activeClockRule != null || _noticeClosing) { _pendingLayerEval = true; return; }
        _pendingLayerEval = false;
        bool hasLayer = HasLayerOptions;
        bool boost = _cfg.LayerFullscreen || _cfg.LayerVideo || _cfg.LayerClassroom;
        if (!hasLayer && !_cfg.HideInFullscreen) { EndFullscreenSession(); return; }
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return;
        // 两种判定分开：严格全屏（覆盖整块屏幕，多为独占）才允许临时隐藏
        bool strictFullscreen = Beta.IsFullscreen(fg, out Rectangle fsRect);
        bool coversWorkArea = strictFullscreen || Beta.CoversWorkArea(fg, out fsRect);

        // 未开启任何显示层级、只勾选“独占全屏遮挡时临时隐藏”：只为严格全屏做隐藏/恢复
        if (!hasLayer)
        {
            if (!strictFullscreen)
            {
                EndFullscreenSession();
                return;
            }
            if (_layerHidden)
            {
                if (_cfg.HideInFullscreen) return;
                EndFullscreenSession();
                return;
            }
            if (!_cfg.HideInFullscreen) { EndFullscreenSession(); return; }
            if (IsClockVisible()) return;
            _layerSavedBounds = new Rectangle(Location, Size);
            _layerSavedScreenIndex = _cfg.ScreenIndex;
            if (TryMoveToFreeScreen(fsRect) && IsClockVisible()) return;
            _layerFullscreenActive = true;
            _layerHidden = true;
            Hide();
            ConfigStore.Log("全屏窗口遮挡，已暂时隐藏时钟");
            return;
        }

        if (!coversWorkArea)
        {
            EndFullscreenSession();
            return;
        }

        // 原先因全屏被隐藏，但现在选项关闭或已不再是严格全屏：先恢复并继续按层级选项重新评估
        if (_layerHidden)
        {
            if (_cfg.HideInFullscreen && strictFullscreen) return;
            EndFullscreenSession();
        }

        if (!_layerFullscreenActive)
        {
            _layerFullscreenActive = true;
            _layerSavedBounds = new Rectangle(Location, Size);
            _layerSavedScreenIndex = _cfg.ScreenIndex;
            _reassertTimer.Start();
        }

        if (boost)
        {
            // 只改 Z 序，不改位置尺寸，也不抢焦点
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            _layerRaised = true;
        }

        if (IsClockVisible()) return;

        // 被全屏窗口盖住：先看有没有别的显示器可用
        if (TryMoveToFreeScreen(fsRect) && IsClockVisible()) return;

        if (_cfg.AdaptiveWindowState) MoveToAvoidCorner();
        if (IsClockVisible()) return;

        // 独占全屏（DirectX）无法被用户态窗口覆盖：按配置临时隐藏…
        if (_cfg.HideInFullscreen && strictFullscreen && !_layerHidden)
        {
            _layerHidden = true;
            Hide();
            ConfigStore.Log("全屏窗口遮挡，已暂时隐藏时钟");
        }
    }

    /// <summary>用命中测试验证时钟是否真的在最上层：中心点命中的窗口应是自身或其子窗口</summary>
    private bool IsClockVisible() => IsClockVisible(out _);

    /// <summary>用中心点命中测试判断时钟是否真的在最上层</summary>
    private bool IsClockVisible(out IntPtr cover)
    {
        cover = IntPtr.Zero;
        if (!Visible || !IsHandleCreated) return false;
        var p = new Native.POINT { X = Left + Width / 2, Y = Top + Height / 2 };

        int style = Native.GetWindowLongEx(Handle);
        bool pierced = (style & Native.WS_EX_TRANSPARENT) != 0;
        if (pierced) Native.SetWindowLongEx(Handle, style & ~Native.WS_EX_TRANSPARENT);
        try
        {
            IntPtr top = Native.WindowFromPoint(p);
            if (top == IntPtr.Zero) return false;
            if (top == Handle || Native.GetAncestor(top, Native.GA_ROOT) == Handle) return true;
            cover = top;
            return false;
        }
        finally
        {
            if (pierced) Native.SetWindowLongEx(Handle, style);
        }
    }

    /// <summary>置顶自愈：外部程序（WPS 放映 / 全屏阅读 /…</summary>
    private void ClockWatchdog()
    {
        try
        {
            if (_pauseHidden)
            {
                if (DateTime.Now >= _cfg.TemporaryDisabledUntil) { RestoreFromPause(); return; }
                UpdateTrayText(); // 暂停期间剩余分钟随时间递减
                return; // 临时关闭期间即使全屏结束也不要把时钟显示出来
            }
            if (IsDisposed || _exiting) return;
            // 被「严格全屏」判定藏起来后：只有“配置仍要求隐藏且前台仍是严格全屏”才继续隐藏
            if (_layerHidden)
            {
                IntPtr fg = Native.GetForegroundWindow();
                bool stillNeedHide = _cfg.HideInFullscreen && fg != IntPtr.Zero && fg != Handle
                    && Beta.IsFullscreen(fg, out _);
                if (!stillNeedHide)
                {
                    if (_layerFullscreenActive) EndFullscreenSession();
                    else
                    {
                        _layerHidden = false;
                        Show();
                        RestoreLayerState();
                        ConfigStore.Log("全屏遮挡结束，恢复显示时钟");
                    }
                }
                return;
            }
            if (!Visible || _menuOpen || _activeClockRule != null || !_cfg.Topmost) return;
            if (!Native.IsTopmost(Handle)) EnsureTopmost();
        }
        catch { }
    }

    private void EnsureTopmost()
    {
        if (!_cfg.Topmost || _layerHidden || !Visible || !IsHandleCreated) return;
        if (_menuOpen) return;
        if (_activeClockRule != null) return;

        if (!Native.IsTopmost(Handle))
        {
            RaiseTopmost();
            ConfigStore.Log("窗口失去置顶，已重新置顶");
            return;
        }

        if (_layerFullscreenActive) return;
        // 只有"显示层级"特性启用时，全屏/最大化才交给 EvaluateLayering 处理
        bool layerActive = _cfg.LayerFullscreen || _cfg.LayerVideo || _cfg.LayerClassroom || _cfg.AdaptiveWindowState;
        IntPtr fg = Native.GetForegroundWindow();
        if (layerActive && fg != IntPtr.Zero
            && (Beta.IsFullscreen(fg, out _) || Beta.CoversWorkArea(fg, out _))) return;

        if (IsClockVisible(out IntPtr cover)) return;
        if (cover == IntPtr.Zero) return;
        // 自家窗口（设置面板 / 提醒横幅）压在上面不算被抢占
        Native.GetWindowThreadProcessId(cover, out uint pid);
        if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return;
        // 只有对手也是顶层窗口时才去夺回，避免和普通前台窗口抢层级造成闪烁
        if (!Native.IsTopmost(cover)) return;
        // 1 秒节流：防止与同样会反复置顶的程序来回抢
        if ((DateTime.UtcNow - _lastTopmostRaiseAt).TotalMilliseconds < 1000) return;
        _lastTopmostRaiseAt = DateTime.UtcNow;
        RaiseTopmost();
        ConfigStore.Log("其他窗口挡住了时钟，已重新置顶");
    }

    private void RaiseTopmost()
    {
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <summary>多显示器场景：迁到未被全屏矩形覆盖的屏幕，并按配置角落摆放</summary>
    private bool TryMoveToFreeScreen(Rectangle fsRect)
    {
        var screens = Screen.AllScreens;
        if (screens.Length <= 1) return false;
        for (int i = 0; i < screens.Length; i++)
        {
            var sc = screens[i];
            var b = sc.WorkingArea;
            if (b == Screen.FromHandle(Handle).WorkingArea) continue;
            Rectangle overlap = Rectangle.Intersect(b, fsRect);
            if ((long)overlap.Width * overlap.Height > (long)b.Width * b.Height / 4) continue;
            int off = JsonMini.Clamp(_cfg.AvoidOffset, 0, 240);
            int x, y;
            switch (_cfg.AvoidCornerMode)
            {
                case AvoidCorner.TopLeft: x = b.Left + off; y = b.Top + off; break;
                case AvoidCorner.BottomRight: x = b.Right - Width - off; y = b.Bottom - Height - off; break;
                case AvoidCorner.BottomLeft: x = b.Left + off; y = b.Bottom - Height - off; break;
                default: x = b.Right - Width - off; y = b.Top + off; break;
            }
            Bounds = new Rectangle(new Point(x, y), Size);
            _baseLocation = new Point(x, y);
            _cfg.ScreenIndex = i;
            _layerAvoided = true;
            ConfigStore.Log("全屏窗口遮挡，已移到另一台显示器");
            _forceRedraw = true;
            RenderFrame();
            return true;
        }
        return false;
    }

    /// <summary>全屏期间低速复核：置顶是否被抢、全屏是否结束；只在会话激活时运行</summary>
    private void ReassertLayering()
    {
        if (!_layerFullscreenActive) { _reassertTimer.Stop(); return; }
        // 提醒期间不要结束全屏会话或还原边界，否则会打断正在播放的提醒；结束后统一评估
        if (_activeClockRule != null || _noticeClosing) { _pendingLayerEval = true; return; }
        Rectangle fsRect2;
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == Handle || fg == IntPtr.Zero)
        {
            EndFullscreenSession();
            return;
        }
        if (!Beta.IsFullscreen(fg, out fsRect2) && !Beta.CoversWorkArea(fg, out fsRect2))
        {
            EndFullscreenSession();
            return;
        }
        if (_layerHidden) return;
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <summary>全屏会话结束：恢复可见性、原位置与原层级</summary>
    private void EndFullscreenSession()
    {
        if (!_layerFullscreenActive && !_layerHidden && !_layerAvoided && !_layerRaised) return;
        _reassertTimer.Stop();
        _layerFullscreenActive = false;
        if (_layerHidden)
        {
            _layerHidden = false;
            if (!_pauseHidden)
            {
                Show();
                ConfigStore.Log("全屏遮挡结束，恢复显示时钟");
            }
        }
        RestoreLayerState();
    }

    private void MoveToAvoidCorner()
    {
        var wa = WorkingArea();
        int off = JsonMini.Clamp(_cfg.AvoidOffset, 0, 240);
        int x, y;
        switch (_cfg.AvoidCornerMode)
        {
            case AvoidCorner.TopLeft: x = wa.Left + off; y = wa.Top + off; break;
            case AvoidCorner.BottomRight: x = wa.Right - Width - off; y = wa.Bottom - Height - off; break;
            case AvoidCorner.BottomLeft: x = wa.Left + off; y = wa.Bottom - Height - off; break;
            default: x = wa.Right - Width - off; y = wa.Top + off; break;
        }
        Bounds = new Rectangle(new Point(x, y), Size);
        _baseLocation = new Point(x, y);
        _layerAvoided = true;
    }

    private void RestoreLayerState()
    {
        if (_layerAvoided && !_layerSavedBounds.IsEmpty)
        {
            Bounds = _layerSavedBounds;
            _baseLocation = _layerSavedBounds.Location;
            _cfg.ScreenIndex = _layerSavedScreenIndex;
            _forceRedraw = true;
            RenderFrame();
        }
        if (_layerRaised)
        {
            Native.SetWindowPos(Handle, _cfg.Topmost ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
        _layerAvoided = false;
        _layerRaised = false;
        _layerSavedBounds = Rectangle.Empty;
    }

    /// <summary>防烧屏偏移开关变化后重新配置定时器（关闭时归零，避免残留偏移）</summary>
    public void ApplyPixelShiftSettings()
    {
        int amp = JsonMini.Clamp(_cfg.PixelShiftAmplitude, 1, 2);
        int interval = JsonMini.Clamp(_cfg.PixelShiftIntervalSeconds, 20, 300);
        _cfg.PixelShiftAmplitude = amp;
        _cfg.PixelShiftIntervalSeconds = interval;
        if (!_cfg.PixelShiftEnabled)
        {
            _shiftX = 0; _shiftY = 0;
            _pixelShiftTimer.Stop();
            _forceRedraw = true;
            RenderFrame();
            return;
        }
        _pixelShiftTimer.Interval = interval * 1000;
        _pixelShiftTimer.Start();
        ConfigStore.Log("防烧屏偏移：开启，幅度 ±" + amp + "px，周期 " + interval + "s");
    }

    /// <summary>随机漂移 ±1~2px；拉出/收回、躲避折叠等动效期间暂停，动效结束后继续</summary>
    private void UpdatePixelShift()
    {
        if (!_cfg.PixelShiftEnabled) return;
        if (_activeClockRule != null || _avoidCanvasActive || _avoidCompact) return;
        int amp = JsonMini.Clamp(_cfg.PixelShiftAmplitude, 1, 2);
        int dx, dy;
        do
        {
            dx = _shiftRandom.Next(-amp, amp + 1);
            dy = _shiftRandom.Next(-amp, amp + 1);
        } while (dx == 0 && dy == 0);
        _shiftX = dx;
        _shiftY = dy;
        _forceRedraw = true;
        RenderFrame();
    }

    /// <summary>显示器设置变化：屏幕索引越界回退主屏，坐标重新夹取到工作区内</summary>
    private void HandleDisplayChanged()
    {
        if (IsDisposed) return;
        var screens = Screen.AllScreens;
        if (screens.Length == 0) return;
        if (_cfg.ScreenIndex >= screens.Length)
        {
            _cfg.ScreenIndex = 0;
            ConfigStore.Log("显示器变化：原屏幕已不存在，回退主屏");
        }
        ApplyPosition(false);
        RecalcSize();
        _forceRedraw = true;
        RenderFrame();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        DisposeTrayIcon();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= _displayChangedHandler;
        try { Microsoft.Win32.SystemEvents.PowerModeChanged -= _powerHandler; } catch { }
        try { Microsoft.Win32.SystemEvents.TimeChanged -= _timeChangedHandler; } catch { }
        try { _watchTimer.Stop(); } catch { }
        try { _timer.Stop(); } catch { }
        try { _motionTimer.Stop(); } catch { }
        try { _calibrationTimer.Stop(); } catch { }
        try { _pixelShiftTimer.Stop(); } catch { }
        try { _reassertTimer.Stop(); } catch { }
        DisposeBannerWindow();
        if (_winEventHook != IntPtr.Zero) { Native.UnhookWinEvent(_winEventHook); _winEventHook = IntPtr.Zero; }
        if (_noticeFontOwned) { try { _noticeFont?.Dispose(); } catch { } }
        if (_memDc != IntPtr.Zero) { Native.DeleteDC(_memDc); _memDc = IntPtr.Zero; }
        if (_screenDc != IntPtr.Zero) { Native.ReleaseDC(IntPtr.Zero, _screenDc); _screenDc = IntPtr.Zero; }
        _measureGfx.Dispose();
        _measureBitmap.Dispose();
        _font.Dispose();
        _dateFont.Dispose();
    }

    /// <summary>唯一合法退出入口：释放资源后正常退出</summary>
    public void CleanExit()
    {
        DebugLog("CleanExit called, exiting=" + _exiting);
        if (_exiting) return;
        _exiting = true;
        try { _timer.Stop(); } catch { }
        try { _motionTimer.Stop(); } catch { }
        try { _calibrationTimer.Stop(); } catch { }
        try { _pixelShiftTimer.Stop(); } catch { }
        try { _reassertTimer.Stop(); } catch { }
        try { AutoStart.CleanupStaleEntries(); } catch { }
        try { ConfigStore.Save(_cfg); } catch { }
        try { _settingsForm?.Close(); } catch { }
        Application.Exit();
    }

    // 消息处理（防误关 + 命令行 + 保持置顶）

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == CmdMsg)
        {
            HandleCommand(m.WParam.ToInt32(), m.LParam);
            return;
        }

        switch (m.Msg)
        {
            case Native.WM_QUERYENDSESSION:
                // 系统准备关机或注销：放行，不能挡住关机
                _sessionEnding = true;
                try { ConfigStore.Save(_cfg); } catch { }
                m.Result = (IntPtr)1;
                return;

            case Native.WM_ENDSESSION:
                if (m.WParam != IntPtr.Zero)
                {
                    _sessionEnding = true;
                    _exiting = true;
                }
                else
                {
                    // 关机/注销被取消：恢复防误关状态，避免后续 WM_CLOSE 被放行
                    _sessionEnding = false;
                }
                break;

            case Native.WM_CLOSE:
                // 拦截：任务栏右键关闭 / SendMessage(WM_CLOSE) 等；关机或注销时放行
                if (!_exiting && !_sessionEnding) return;
                break;

            case Native.WM_SYSCOMMAND:
                // 拦截 Alt+F4 / 系统菜单关闭
                if ((m.WParam.ToInt64() & 0xFFF0) == Native.SC_CLOSE && !_exiting) return;
                break;

            case Native.WM_DISPLAYCHANGE:
                // 分辨率/显示器变化后重新贴角，防止窗口移出可视区
                ApplyPosition(true);
                break;

            case Native.WM_WINDOWPOSCHANGING:
                // 置顶时强制保持 HWND_TOPMOST，防止被其他窗口抢占层级
                if (_cfg.Topmost && m.LParam != IntPtr.Zero)
                {
                    var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
                    wp.flags &= unchecked((uint)~Native.SWP_NOZORDER);
                    wp.hwndInsertAfter = Native.HWND_TOPMOST;
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
                break;
        }
        base.WndProc(ref m);
    }

    // 命令行命令处理

    private static void DebugLog(string msg)
    {
        ConfigStore.Log("[Debug] " + msg);
    }

    private void HandleCommand(int cmd, IntPtr data)
    {
        int d = data.ToInt32();
        switch ((Cmd)cmd)
        {
            case Cmd.Exit: CleanExit(); break;
            case Cmd.OpenSettings: ScheduleShowSettings(); break;
            case Cmd.TogglePierce: ApplyPierce(ResolveBool(d, _cfg.MousePierce)); break;
            case Cmd.ToggleTopmost: ApplyTopmost(ResolveBool(d, _cfg.Topmost)); break;
            case Cmd.ToggleSeconds: ApplySeconds(ResolveBool(d, _cfg.ShowSeconds)); break;
            case Cmd.SetPosition: ApplyPresetIndex(d); break;
            case Cmd.SetOpacity: ApplyOpacity(d); break;
            case Cmd.SetFontSize: ApplyFontSize(d); break;
            case Cmd.SetAutoStart: ApplyAutoStart(ResolveBool(d, _cfg.AutoStart)); break;
            case Cmd.Toggle24Hour: Apply24Hour(ResolveBool(d, _cfg.Use24Hour)); break;
            case Cmd.TestClock: TestFirstClockRule(); break;
            case Cmd.ToggleAvoidance: ApplyMouseAvoidance(ResolveBool(d, _cfg.MouseAvoidance)); break;
            case Cmd.PauseClock:
                if (d < 0) { _cfg.DisabledForDate = GetDisplayNow().Date; ConfigStore.Save(_cfg); }
                else SetClockPause(TimeSpan.FromMinutes(d));
                break;
        }
    }

    private static bool ResolveBool(int v, bool current)
        => v == 1 ? true : v == 0 ? false : !current;

    // 时间渲染

    private string FormatText(DateTime t)
    {
        string time = FormatTimeOnly(t);
        if (!_cfg.ShowDate) return time;

        string date = FormatDateOnly(t);
        if (date.Length == 0) return time;

        if (_cfg.DatePosition == DatePosition.Top || _cfg.DatePosition == DatePosition.Bottom)
            return (_cfg.DatePosition == DatePosition.Top ? date + "\n" + time : time + "\n" + date);
        return _cfg.DatePosition == DatePosition.Left ? date + " " + time : time + " " + date;
    }

    /// <summary>按「年/月/日」勾选组合出日期文字（不合并时间）</summary>
    private string FormatDateOnly(DateTime t)
    {
        // 固定使用公历与西文数字，避免系统区域/非公历日历导致年月日数字变化
        var ci = CultureInfo.InvariantCulture;
        string s = (_cfg.ShowYear ? t.ToString("yyyy年", ci) : "") +
                   (_cfg.ShowMonth ? t.ToString("M月", ci) : "") +
                   (_cfg.ShowDay ? t.ToString("d日", ci) : "");
        if (_cfg.ShowWeekday) s += (s.Length > 0 ? " " : "") + WeekdayText(t);
        return s;
    }

    /// <summary>中文星期几；不依赖系统区域设置，避免英文系统显示成 Tuesday</summary>
    private static string WeekdayText(DateTime t)
    {
        string[] names = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
        return names[(int)t.DayOfWeek];
    }

    private string FormatTimeOnly(DateTime t)
    {
        // 12/24 小时制与 AM/PM 解耦：AM/PM 只在 12 小时制下附加；固定区域格式，中文系统也输出 AM / PM
        var ci = CultureInfo.InvariantCulture;
        string time = _cfg.Use24Hour
            ? (_cfg.ShowSeconds ? t.ToString("HH:mm:ss", ci) : t.ToString("HH:mm", ci))
            : (_cfg.ShowSeconds ? t.ToString("h:mm:ss", ci) : t.ToString("h:mm", ci));
        if (!_cfg.Use24Hour && _cfg.ShowAmPm) time += t.ToString(" tt", ci);
        return time;
    }

    private DateTime GetDisplayNow() => DateTime.Now + _clockOffset;

    private void RefreshTimeCalibration()
    {
        if (_cfg.TimeCalibration == TimeCalibrationMode.System)
        {
            _calibrationTimer.Stop();
            // 作废所有在途请求：否则后台返回时会把偏移又写回来
            _calibrationSeq++;
            _calibrationRequestKey = "";
            _calibrationInProgress = false;
            _clockOffset = TimeSpan.Zero;
            _calibrationStatus = "使用系统时间";
            UpdateTickInterval();
            _forceRedraw = true;
            RenderFrame();
            ConfigStore.Log("时间校准：使用系统时间");
            return;
        }
        if (!_calibrationTimer.Enabled) _calibrationTimer.Start();
        string requestKey = _cfg.TimeCalibration + "|" + (_cfg.TimeServer ?? "");
        bool sourceChanged = !string.Equals(requestKey, _calibrationRequestKey, StringComparison.Ordinal);
        _calibrationRequestKey = requestKey;
        if (_calibrationInProgress)
        {
            if (!sourceChanged) return;
            _calibrationSeq++;
            _calibrationInProgress = false;
        }
        _calibrationInProgress = true;
        int seq = ++_calibrationSeq;
        var servers = ServerList();
        _calibrationStatus = "校准中…";
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            TimeSpan offset = TimeSpan.Zero;
            string usedServer = servers.Count > 0 ? servers[0] : "";
            Exception? lastError = null;
            foreach (var server in servers)
            {
                try
                {
                    offset = TimeCalibration.QueryOffset(server);
                    usedServer = server;
                    lastError = null;
                    break;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    ConfigStore.Log("校准源不可用（" + server + "）：" + ex.Message);
                }
            }
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    // 代际不一致说明期间切回了系统时间或换了校准源，这次结果作废
                    if (seq != _calibrationSeq) return;
                    _calibrationInProgress = false;
                    if (lastError == null)
                    {
                        _clockOffset = offset;
                        _calibrationStatus = "已校准 · 偏差 " + offset.TotalMilliseconds.ToString("0") + " ms · 源 " + usedServer;
                        _calibrationTimer.Interval = CalibrationOkInterval;
                        ConfigStore.Log("时间校准成功：" + usedServer + "，偏差 " + offset.TotalMilliseconds.ToString("0") + "ms");
                        if (_cfg.TimeCalibration == TimeCalibrationMode.DefaultServer && Math.Abs(offset.TotalSeconds) > 1.0 && !_calibrationMismatchLogged)
                        {
                            ConfigStore.Log("本机时间与网络时间相差超过 1 秒，已按网络时间显示");
                            _calibrationMismatchLogged = true;
                        }
                    }
                    else
                    {
                        _clockOffset = TimeSpan.Zero;
                        string reason = lastError.Message.Length > 60 ? lastError.Message.Substring(0, 60) : lastError.Message;
                        _calibrationStatus = "校准失败，改用系统时间：" + reason;
                        _calibrationTimer.Interval = CalibrationRetryInterval;
                        ConfigStore.Log("全部校准源均失败，改用系统时间：" + lastError.Message);
                    }
                    UpdateTickInterval();
                    _forceRedraw = true;
                    RenderFrame();
                    SyncSettings();
                }));
            }
            catch (InvalidOperationException) { /* 窗体在后台回调期间关闭或释放 */ }
            catch (Exception ex) { ConfigStore.Log("时间校准回到界面失败：" + ex.Message); }
        });
    }

    /// <summary>当前可用的校准源：默认模式按内置列表依次回退，自定义模式只用用户填写的地址</summary>
    private List<string> ServerList()
    {
        if (_cfg.TimeCalibration == TimeCalibrationMode.DefaultServer)
            return new List<string> { DefaultCalibrationServer, "https://www.baidu.com", "https://www.microsoft.com" };
        return new List<string> { _cfg.TimeServer };
    }

    public void TestClockRule(ClockRule rule)
    {
        FinishNoticeImmediately(interrupted: true);
        _pendingRules.Clear();
        _testRepeatLeft = 3;
        ConfigStore.Log("测试提醒：" + rule.Text);
        StartClockRule(rule, isTest: true);
    }

    private void StartClockRule(ClockRule rule, bool isTest)
    {
        // 全屏遮挡期间被临时隐藏：提醒必须可见，先显示出来，结束再隐藏回去
        if (_layerHidden && !Visible)
        {
            _layerHidden = false;
            _hiddenForNotice = true;
            Show();
            ConfigStore.Log("全屏遮挡时到点，临时显示时钟");
        }
        // 临时关闭期间点“测试”：临时显示时钟让用户看到提醒，结束后再隐藏回去
        if (isTest && _pauseHidden)
        {
            _pauseTestVisible = true;
            if (!Visible) Show();
            EnsureTopmost();
            ConfigStore.Log("临时关闭期间测试提醒，临时显示时钟");
        }
        RestoreFromAvoidance();
        _noticeBaseWidth = Width;
        _noticeBaseHeight = Height;
        _baseLocation = Location;
        var workingArea = WorkingArea();
        _noticeDir = rule.NoticeDir;
        _noticeProgress = 0f;
        _noticeClosing = false;
        _repeatNoticeAt = DateTime.MinValue;
        _noticeIsTest = isTest;
        _noticeTextColor = _cfg.TextColor;
        _activeClockRule = rule;
        _lastRule = rule;
        _noticeUntil = GetDisplayNow().AddSeconds(Math.Max(1, rule.DisplaySeconds));
        int baseW = Math.Max(1, _noticeBaseWidth);
        int baseH = Math.Max(1, _noticeBaseHeight);

        _noticeWrappedLines = new List<string>();
        _noticeLineWidths = new List<float>();

        if (rule.BannerScroll)
        {
            // 横幅独立成层：横贯整个屏幕的一条文字带，时钟窗口的尺寸、位置、拖动全部不受影响
            var screenObj = Screen.FromPoint(new Point(_baseLocation.X + baseW / 2, _baseLocation.Y + baseH / 2));
            var screen = screenObj.Bounds;
            var bannerWa = screenObj.WorkingArea;
            int w = Math.Max(240, screen.Width);
            SetNoticeFont(FitNoticeFont(rule.Text, w - _pad * 2 - _cfg.OutlineWidth * 2));
            SizeF sz = _measureGfx.MeasureString(rule.Text, _noticeFont, PointF.Empty, StringFormat.GenericTypographic);
            CacheSingleNoticeLine(rule.Text ?? "", sz);
            _bannerTextWidth = (int)Math.Ceiling(sz.Width);
            int bannerH = JsonMini.Clamp((int)Math.Ceiling(sz.Height) + 4 + _cfg.OutlineWidth * 2, 24,
                                         Math.Max(24, bannerWa.Height - 24));
            _bannerBandHeight = bannerH;
            int clockY = _baseLocation.Y;
            bool above = clockY - bannerH >= bannerWa.Top;
            int bandTop = above ? clockY - bannerH : clockY + baseH;
            bandTop = JsonMini.Clamp(bandTop, bannerWa.Top, Math.Max(bannerWa.Top, bannerWa.Bottom - bannerH));
            _bannerBandAbove = above;
            _noticePanelWidth = w;
            _noticePanelHeight = bannerH;
            _noticeClockOffset = 0;
            _noticeClockOffsetY = 0;
            _noticeFromLeft = false;
            int pxPerSec = 20 + JsonMini.Clamp(rule.BannerSpeedMs, 16, 500) / 2;
            _bannerBandRect = new Rectangle(screen.Left, bandTop, screen.Width, bannerH);
            var banner = EnsureBannerWindow();
            banner.AnchorBottom = above;
            banner.ShowBand(rule.Text ?? "", _noticeFont, _noticeTextColor, _cfg.BackgroundColor, _cfg.OutlineColor,
                            _cfg.OutlineWidth, _bannerBandRect, rule.BannerRightToLeft, pxPerSec, _cfg.Opacity);
        }
        else if (_noticeDir == NoticeDirection.Up || _noticeDir == NoticeDirection.Down)
        {
            DisposeBannerWindow();
            // 上下拉出：窗口纵向扩展，面板贴在时钟上方或下方
            int contentW = Math.Max(1, baseW - _pad * 2 - _cfg.OutlineWidth * 2);
            int roomAbove = Math.Max(0, _baseLocation.Y - workingArea.Top);
            int roomBelow = Math.Max(0, workingArea.Bottom - (_baseLocation.Y + baseH));
            NoticeDirection dir = _noticeDir;
            if (dir == NoticeDirection.Up && roomAbove < 40 && roomBelow > roomAbove) dir = NoticeDirection.Down;
            else if (dir == NoticeDirection.Down && roomBelow < 40 && roomAbove > roomBelow) dir = NoticeDirection.Up;
            _noticeDir = dir;
            int room = dir == NoticeDirection.Up ? roomAbove : roomBelow;
            // 不影响时钟本体的前提下，按所选方向的实际剩余空间限制面板高度，避免被屏幕边缘裁掉
            int maxPanelH = Math.Max(1, Math.Min(room, workingArea.Height - baseH - 16));
            int minPanelH = Math.Min(40, maxPanelH);
            int panelH;
            if (_cfg.WrapText)
            {
                panelH = PrepareWrappedNotice(rule.Text ?? "", contentW, maxPanelH);
                panelH = JsonMini.Clamp(panelH, minPanelH, maxPanelH);
            }
            else
            {
                SetNoticeFont(FitNoticeFont(rule.Text, contentW));
                SizeF sz = _measureGfx.MeasureString(rule.Text, _noticeFont, PointF.Empty, StringFormat.GenericTypographic);
                CacheSingleNoticeLine(rule.Text ?? "", sz);
                panelH = (int)Math.Ceiling(sz.Height) + _pad * 2 + _cfg.OutlineWidth * 2;
                panelH = JsonMini.Clamp(panelH, minPanelH, maxPanelH);
            }
            _noticePanelWidth = baseW;
            _noticePanelHeight = panelH;
            _noticeFromLeft = false;
            _noticeClockOffset = 0;
            int y = dir == NoticeDirection.Up
                ? _baseLocation.Y - _noticePanelHeight
                : _baseLocation.Y;
            _noticeClockOffsetY = dir == NoticeDirection.Up ? _noticePanelHeight : 0;
            Bounds = new Rectangle(new Point(_baseLocation.X, y), new Size(baseW, baseH + _noticePanelHeight));
        }
        else
        {
            // 左右拉出（原有逻辑）：面板从时钟一侧伸出去
            DisposeBannerWindow();
            bool fromLeft = _cfg.ClockNoticeFromLeft;
            int roomLeft = Math.Max(0, _baseLocation.X - workingArea.Left);
            int roomRight = Math.Max(0, workingArea.Right - (_baseLocation.X + baseW));
            int preferred = fromLeft ? roomLeft : roomRight;
            int opposite = fromLeft ? roomRight : roomLeft;
            if (preferred < baseW && opposite > preferred) fromLeft = !fromLeft;
            _noticeFromLeft = fromLeft;

            int available = _cfg.NoticeMovesClock
                ? Math.Max(1, workingArea.Width - baseW - 8)
                : Math.Max(1, fromLeft ? roomLeft : roomRight);
            int maxPanel = Math.Max(1, available);
            int minPanel = Math.Min(baseW, maxPanel);
            int wantedPanel;
            int panelH = baseH;

            if (_cfg.WrapText)
            {
                SetNoticeFont(_font);
                SizeF prefSize = _measureGfx.MeasureString(rule.Text, _noticeFont, PointF.Empty, StringFormat.GenericTypographic);
                wantedPanel = (int)Math.Ceiling(prefSize.Width) + _pad * 2 + _cfg.OutlineWidth * 2;
                _noticePanelWidth = Math.Min(Math.Max(minPanel, wantedPanel), maxPanel);
                int contentW = Math.Max(1, _noticePanelWidth - _pad * 2 - _cfg.OutlineWidth * 2);
                int maxPanelH = Math.Max(baseH, workingArea.Height - 8);
                int desiredH = PrepareWrappedNotice(rule.Text ?? "", contentW, maxPanelH);
                panelH = Math.Min(Math.Max(baseH, desiredH), maxPanelH);
            }
            else
            {
                SetNoticeFont(FitNoticeFont(rule.Text, Math.Max(1, available - _pad * 2 - _cfg.OutlineWidth * 2)));
                SizeF noticeSize = _measureGfx.MeasureString(rule.Text, _noticeFont, PointF.Empty, StringFormat.GenericTypographic);
                CacheSingleNoticeLine(rule.Text ?? "", noticeSize);
                wantedPanel = (int)Math.Ceiling(noticeSize.Width) + _pad * 2 + _cfg.OutlineWidth * 2;
                _noticePanelWidth = Math.Min(Math.Max(minPanel, wantedPanel), maxPanel);
                // 既没开自动换行也没开滚动时，超长文字只能被裁切：日志里点明，别让用户以为是丢字
                int fitContentWidth = Math.Max(1, _noticePanelWidth - _pad * 2 - _cfg.OutlineWidth * 2);
                if (noticeSize.Width > fitContentWidth + 1)
                    ConfigStore.Log("提醒文字过长：已缩到最小字号仍超出面板宽度，末尾会被裁切；可开启“自动换行”或给该规则开启“滚动显示”");
            }

            _noticePanelHeight = panelH;
            int windowH = Math.Max(baseH, panelH);
            int extra = windowH - baseH;
            int windowY = _baseLocation.Y;
            int clockOffsetY = 0;
            if (extra > 0)
            {
                int idealY = _baseLocation.Y - extra / 2;
                windowY = JsonMini.Clamp(idealY, workingArea.Top,
                    Math.Max(workingArea.Top, workingArea.Bottom - windowH));
                clockOffsetY = _baseLocation.Y - windowY;
            }
            _noticeClockOffsetY = clockOffsetY;

            int totalWidth = baseW + _noticePanelWidth;
            int x = fromLeft ? _baseLocation.X - _noticePanelWidth : _baseLocation.X;
            if (_cfg.NoticeMovesClock)
            {
                // 时钟与面板作为一个整体在屏幕内平移；不能再把时钟按原坐标反推回去，否则面板会被窗口/屏幕裁切或压住时钟
                x = JsonMini.Clamp(x, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - totalWidth));
            }
            _noticeClockOffset = fromLeft ? _noticePanelWidth : 0;
            Bounds = new Rectangle(new Point(x, windowY), new Size(totalWidth, windowH));
        }

        if (rule.PlaySound) Beta.PlaySound(rule.CustomSoundFile);
        ConfigStore.Log((isTest ? "提醒测试" : "提醒触发") + "：" + rule.Text);
        _forceRedraw = true;
        _timer.Interval = 250;
        UpdateMotionTimer();
        RenderFrame();
    }

    /// <summary>立即结束提醒并恢复基准尺寸；interrupted=true 时不执行命令、不排下一次重播</summary>
    private void FinishNoticeImmediately(bool interrupted)
    {
        bool wasActive = _activeClockRule != null || _noticeClosing;
        DisposeBannerWindow();
        _activeClockRule = null;
        _noticeClosing = false;
        _noticeProgress = 0f;
        if (wasActive)
        {
            Bounds = new Rectangle(_baseLocation, new Size(
                _noticeBaseWidth > 0 ? _noticeBaseWidth : Width,
                _noticeBaseHeight > 0 ? _noticeBaseHeight : Height));
            if (_resizeDeferred) { _resizeDeferred = false; RecalcSize(); _baseLocation = Location; }
            _forceRedraw = true;
            RenderFrame();
        }
        UpdateMotionTimer();
        UpdateTickInterval();
        if (_hiddenForNotice)
        {
            _hiddenForNotice = false;
            if (_layerFullscreenActive && _cfg.HideInFullscreen)
            {
                // 仍在独占全屏里：提醒结束后重新隐藏；若播放期间全屏已退出，交给结束后的评估恢复
                IntPtr fg = Native.GetForegroundWindow();
                bool stillFullscreen = fg != IntPtr.Zero && fg != Handle && Beta.IsFullscreen(fg, out _);
                if (stillFullscreen) { _layerHidden = true; Hide(); }
                else _pendingLayerEval = true;
            }
        }
        if (_pauseTestVisible)
        {
            _pauseTestVisible = false;
            if (_pauseHidden && _cfg.TemporaryDisabledUntil > DateTime.Now && Visible) Hide();
        }
        bool isTest = _noticeIsTest;
        _noticeIsTest = false;
        if (interrupted)
        {
            _repeatNoticeAt = DateTime.MinValue;
            _testRepeatLeft = 0;
        }
        else if (wasActive && _lastRule != null)
        {
            // 正常播完后才执行命令（可管理员），失败只记日志
            if (_lastRule.CmdAfterNotice)
                Beta.RunCommand(_lastRule.CmdText, _lastRule.CmdAsAdmin, isTest);
            // 循环拉出收回：按设定间隔再次播放同一条提醒
            if (_lastRule.RepeatNotice && (isTest || _lastRule.RepeatMode != ClockRepeatMode.Disabled))
            {
                bool allow = !isTest || _testRepeatLeft > 0;
                if (allow)
                {
                    if (isTest) _testRepeatLeft--;
                    int gap = JsonMini.Clamp(_lastRule.RepeatNoticeIntervalSeconds, 1, 3600);
                    _repeatNoticeAt = DateTime.Now.AddSeconds(gap);
                    _repeatIsTest = isTest;
                    ConfigStore.Log((isTest ? "测试循环" : "循环拉出") + "：间隔 " + gap + " 秒后重播"
                        + (isTest ? "（测试剩余 " + _testRepeatLeft + " 次）" : ""));
                }
                else
                {
                    _repeatNoticeAt = DateTime.MinValue;
                    ConfigStore.Log("已重复播放 3 次，停止");
                }
            }
        }
        else if (isTest)
        {
            ConfigStore.Log("测试结束：未设置「提醒后执行命令」和「循环拉出」");
        }
        // 循环拉出的下一次时间在上方才确定，这里必须以最终状态重新对齐主定时器，避免被分钟休眠拖后
        UpdateTickInterval();
        // 提醒期间发生的前景变化/层级选项变更延后到这里重新评估
        if (_pendingLayerEval && IsHandleCreated && !IsDisposed)
        {
            _pendingLayerEval = false;
            try { BeginInvoke((Action)EvaluateLayering); }
            catch { _pendingLayerEval = true; }
        }
    }

    /// <summary>收起面板：与拉出相同的缓动反向播放，不再瞬间跳回</summary>
    private void BeginCloseNotice()
    {
        if (_activeClockRule == null || _noticeClosing) return;
        _noticeClosing = true;
        _timer.Interval = 250;
        UpdateMotionTimer();
    }

    /// <summary>提醒期间窗口若正处于躲避折叠，先还原成完整时钟再计算面板基准</summary>
    private void RestoreFromAvoidance()
    {
        if (!_avoidCanvasActive && !_avoidCompact && !_avoidUnfolding) return;
        int w = _avoidBaseWidth > 0 ? _avoidBaseWidth : Width;
        int h = _avoidBaseHeight > 0 ? _avoidBaseHeight : Height;
        _avoidCanvasActive = false;
        _avoidCompact = false;
        _avoidUnfolding = false;
        _avoidProgress = 0f;
        Bounds = new Rectangle(_baseLocation, new Size(w, h));
        if (_resizeDeferred) { _resizeDeferred = false; RecalcSize(); _baseLocation = Location; }
        _forceRedraw = true;
    }

    /// <summary>提醒文字超出可用宽度时逐级缩小字号（最低 40%）；先用最小字号探测，极长文本不再重复测 12 次</summary>
    private Font FitNoticeFont(string text, float maxContentWidth)
    {
        if (maxContentWidth <= 0 || string.IsNullOrEmpty(text)) return _font;
        SizeF sz = _measureGfx.MeasureString(text, _font, PointF.Empty, StringFormat.GenericTypographic);
        if (sz.Width <= maxContentWidth) return _font;

        // 按实际需要的比例直接算缩放系数（旧实现最低只到 40%，再长的文本整段被裁掉，
        // 与 README「自动缩小保证完整可见」不符）。下限 25%，仍放不下才交给绘制端裁切。
        const float floorScale = 0.25f;
        float scale = Math.Max(floorScale, Math.Min(1f, maxContentWidth / Math.Max(1f, sz.Width)));
        var font = new Font(_font.FontFamily, _font.Size * scale, _font.Style, GraphicsUnit.Pixel);
        // 字体度量不是严格线性，量一遍再校正，最多 4 轮
        for (int i = 0; i < 4; i++)
        {
            SizeF m = _measureGfx.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
            if (m.Width <= maxContentWidth) break;
            float next = Math.Max(floorScale, scale * maxContentWidth / Math.Max(1f, m.Width));
            if (Math.Abs(next - scale) < 0.01f) break;
            scale = next;
            font.Dispose();
            font = new Font(_font.FontFamily, _font.Size * scale, _font.Style, GraphicsUnit.Pixel);
        }
        return font;
    }

    private BannerWindow EnsureBannerWindow()
    {
        if (_bannerWindow == null || _bannerWindow.IsDisposed)
        {
            _bannerWindow = new BannerWindow();
        }
        return _bannerWindow;
    }

    private void DisposeBannerWindow()
    {
        try { _bannerWindow?.DisposeBand(); _bannerWindow?.Dispose(); } catch { }
        _bannerWindow = null;
    }

    private void SetNoticeFont(Font font)
    {
        if (_noticeFont == font) return;
        if (_noticeFontOwned) { try { _noticeFont?.Dispose(); } catch { } }
        _noticeFont = font;
        _noticeFontOwned = font != _font;
    }

    private void CacheSingleNoticeLine(string text, SizeF measured)
    {
        _noticeWrappedLines = new List<string> { text ?? "" };
        _noticeLineWidths = new List<float> { measured.Width };
    }

    /// <summary>按实际换行结果预计算面板高度并缓存每行宽度；超高时逐级缩小字号，绘制阶段不再测量</summary>
    private int PrepareWrappedNotice(string text, int maxWidth, int maxHeight)
    {
        SetNoticeFont(_font);
        var format = StringFormat.GenericTypographic;
        var lines = WrapForHeight(_font, text, maxWidth, maxHeight, out int lineH, out int totalH, out bool truncated);
        if (truncated || totalH > maxHeight)
        {
            float baseSize = _font.Size;
            Font? fallback = null;
            List<string>? fallbackLines = null;
            bool fallbackTruncated = false;
            int fallbackLineH = lineH, fallbackTotal = totalH;
            Font? fitted = null;
            for (float scale = 0.9f; scale >= 0.249f; scale -= 0.08f)
            {
                float px = Math.Max(8f, baseSize * scale);
                var candidate = new Font(_font.FontFamily, px, _font.Style, GraphicsUnit.Pixel);
                var candidateLines = WrapForHeight(candidate, text, maxWidth, maxHeight,
                    out int candidateLineH, out int candidateTotal, out bool candidateTruncated);
                if (!candidateTruncated && candidateTotal <= maxHeight)
                {
                    fallback?.Dispose();
                    fallback = null;
                    fitted = candidate;
                    lines = candidateLines;
                    lineH = candidateLineH;
                    totalH = candidateTotal;
                    truncated = false;
                    break;
                }
                fallback?.Dispose();
                fallback = candidate;
                fallbackLines = candidateLines;
                fallbackLineH = candidateLineH;
                fallbackTotal = candidateTotal;
                fallbackTruncated = candidateTruncated;
            }
            if (fitted != null)
            {
                SetNoticeFont(fitted);
            }
            else if (fallback != null)
            {
                // 极长文本缩到最小字号仍放不下时，只保留可见行并在末行加省略号，避免每帧绘制大量屏外文字
                SetNoticeFont(fallback);
                lines = fallbackLines ?? new List<string> { text ?? "" };
                lineH = fallbackLineH;
                totalH = fallbackTotal;
                truncated = fallbackTruncated;
            }
        }
        if (truncated && lines.Count > 0)
            AppendEllipsisToLastLine(lines, Math.Max(1, maxWidth), _noticeFont, format);
        _noticeWrappedLines = lines;
        _noticeLineWidths = new List<float>(lines.Count);
        foreach (string line in lines)
            _noticeLineWidths.Add(_measureGfx.MeasureString(line, _noticeFont, PointF.Empty, format).Width);
        return totalH;
    }

    /// <summary>按给定字号试排：只计算到能放进 maxHeight 的可见行数，超长文本提前停止</summary>
    private List<string> WrapForHeight(Font font, string text, int maxWidth, int maxHeight,
        out int lineH, out int totalH, out bool truncated)
    {
        lineH = (int)Math.Ceiling(font.GetHeight()) + 4;
        int chrome = _pad * 2 + _cfg.OutlineWidth * 2;
        int contentBudget = Math.Max(1, maxHeight - chrome);
        int maxLines = Math.Max(1, contentBudget / Math.Max(1, lineH));
        var lines = Beta.WrapLines(_measureGfx, text, font, Math.Max(1, maxWidth), maxLines, out truncated);
        totalH = lines.Count * lineH + chrome;
        return lines;
    }

    private void AppendEllipsisToLastLine(List<string> lines, int maxWidth, Font font, StringFormat format)
    {
        const string ellipsis = "…";
        int index = lines.Count - 1;
        string last = lines[index] ?? "";
        if (last.Length == 0) { lines[index] = ellipsis; return; }
        if (_measureGfx.MeasureString(last + ellipsis, font, PointF.Empty, format).Width <= maxWidth)
        {
            lines[index] = last + ellipsis;
            return;
        }
        int lo = 0, hi = last.Length - 1, best = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            string candidate = last.Substring(0, mid) + ellipsis;
            if (_measureGfx.MeasureString(candidate, font, PointF.Empty, format).Width <= maxWidth)
            {
                best = mid;
                lo = mid + 1;
            }
            else hi = mid - 1;
        }
        lines[index] = last.Substring(0, best) + ellipsis;
    }

    private void TestFirstClockRule()
    {
        var rule = _cfg.ClockRules.FirstOrDefault();
        if (rule != null) TestClockRule(rule);
    }

    public void ApplyDisplayOptions()
    {
        _forceRedraw = true;
        RecalcSize();
        RenderFrame();
        ConfigStore.Log("时间显示选项/文字布局已更新");
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    /// <summary>仅当时间校准模式或服务器变化时调用，避免切换日期/对齐等显示项误触发重新校准</summary>
    public void ApplyCalibrationSettings()
    {
        RefreshTimeCalibration();
        UpdateTickInterval();
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Log("时间校准设置已更新");
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    private void CheckClockRules()
    {
        DateTime now = GetDisplayNow();
        if (_activeClockRule != null)
        {
            if (!_noticeClosing && now >= _noticeUntil) BeginCloseNotice();
            return;
        }
        if (_noticeClosing) return;

        // 临时关闭 / 当天关闭 / 暂停隐藏期间不消费排队提醒，避免解除后补放陈旧提醒
        if (_pauseHidden || _cfg.DisabledForDate.Date == now.Date
            || _cfg.TemporaryDisabledUntil > DateTime.Now)
        {
            _pendingRules.Clear();
            return;
        }

        // 同一分钟内的多条提醒排队依次播放，不再只显示第一条
        if (_pendingRules.Count > 0)
        {
            StartClockRule(_pendingRules.Dequeue(), isTest: false);
            return;
        }

        bool enqueued = false;
        foreach (var rule in _cfg.ClockRules)
        {
            if (rule.RepeatMode == ClockRepeatMode.Disabled ||
                (rule.RepeatMode == ClockRepeatMode.Once && rule.LastTriggeredDate != DateTime.MinValue) ||
                rule.LastTriggeredDate.Date == now.Date) continue;
            // 宽限窗口补触发：休眠/未运行跨过设定分钟后，只要还在 10 分钟内就补一次…
            // 跨零点：此刻已过零点时，「昨天那一场」同样是候选，否则 23:58 的提醒在 00:03 永远等不到
            DateTime scheduled = now.Date.AddMinutes(rule.TimeMinutes);
            if (now < scheduled) scheduled = scheduled.AddDays(-1);
            if ((now - scheduled).TotalMinutes > MissedGraceMinutes) continue;
            // 该场次已经触发过就不再补：记录的是“场次日期”，不是“今天”，跨零点补响不会顶掉今晚那一场
            if (rule.LastTriggeredDate.Date >= scheduled.Date) continue;
            DateTime fireDay = scheduled.Date;
            bool dayMatches = rule.DayMode == ClockDayMode.EveryDay ||
                (rule.DayMode == ClockDayMode.Weekdays && fireDay.DayOfWeek >= DayOfWeek.Monday && fireDay.DayOfWeek <= DayOfWeek.Friday) ||
                (rule.DayMode == ClockDayMode.SpecificDate && rule.SpecificDate.Date == fireDay);
            if (!dayMatches) continue;
            if (rule.DisplaySeconds <= 0)
            {
                // 显示时长为 0 的规则说了等于没说，不标记已触发，留到下次编辑
                ConfigStore.Log("提醒显示时长为 0，已跳过：" + rule.Text);
                continue;
            }
            rule.LastTriggeredDate = fireDay;
            _pendingRules.Enqueue(rule);
            enqueued = true;
        }
        if (enqueued)
        {
            ConfigStore.Save(_cfg);
            StartClockRule(_pendingRules.Dequeue(), isTest: false);
        }
    }

    private void AnimateOverlays()
    {
        if (_activeClockRule != null)
        {
            // 收回动画固定步长，不能沿用逐字播放的超长总时长，否则提醒会长时间卡在展开状态
            float step = _noticeClosing ? 0.045f : NoticeProgressStep();
            if (_noticeClosing)
            {
                _noticeProgress = Math.Max(0f, _noticeProgress - step);
                _forceRedraw = true;
                if (_noticeProgress <= 0f) FinishNoticeImmediately(interrupted: false);
            }
            else
            {
                _noticeProgress = Math.Min(1f, _noticeProgress + step);
                _forceRedraw = true;
            }
            if ((_activeClockRule ?? _lastRule)?.BannerScroll == true && _bannerTextWidth > 0) AdvanceBanner();
        }

        UpdateMouseAvoidance();
        if (_avoidCanvasActive)
        {
            float next = _avoidProgress + (_avoidUnfolding ? -0.05f : 0.05f);
            _avoidProgress = JsonMini.Clamp(next, 0f, 1f);
            _forceRedraw = true;
            if (_avoidUnfolding && _avoidProgress <= 0f)
            {
                Bounds = new Rectangle(_baseLocation, new Size(_avoidBaseWidth, _avoidBaseHeight));
                _avoidCanvasActive = false;
                _avoidCompact = false;
                _avoidUnfolding = false;
                if (_resizeDeferred) { _resizeDeferred = false; RecalcSize(); _baseLocation = Location; }
                _forceRedraw = true;
                RenderFrame();
            }
            else if (!_avoidUnfolding && _avoidProgress >= 1f)
            {
                Bounds = new Rectangle(_avoidTileScreenLocation, new Size(_avoidTileSize, _avoidTileSize));
                _avoidCanvasActive = false;
                _avoidCompact = true;
                _forceRedraw = true;
            }
        }
        if (_avoidCanvasActive || _avoidCompact || _activeClockRule != null)
        {
            RenderFrame();
        }
        UpdateMotionTimer();
    }

    /// <summary>只有提醒动画/横幅滚动期间才需要 30fps；仅开启鼠标躲避待机时用 200ms 低频探测光标，否则直接停表</summary>
    private void UpdateMotionTimer()
    {
        bool bannerScrolling = _activeClockRule != null && _activeClockRule.BannerScroll
            && _bannerTextWidth > 0 && _bannerWindow != null;
        bool animating = _noticeClosing || _avoidCanvasActive || bannerScrolling
            || (_activeClockRule != null && _noticeProgress < 1f);
        if (animating)
        {
            if (_motionTimer.Interval != 33) _motionTimer.Interval = 33;
            if (!_motionTimer.Enabled) _motionTimer.Start();
            return;
        }
        // 关闭躲避时若仍处于折叠态，需要保留几拍定时器把完整时钟还原出来
        bool idleAvoid = !_pauseHidden && (_cfg.MouseAvoidance || _avoidCompact);
        if (idleAvoid)
        {
            if (_motionTimer.Interval != 200) _motionTimer.Interval = 200;
            if (!_motionTimer.Enabled) _motionTimer.Start();
            return;
        }
        if (_motionTimer.Enabled) _motionTimer.Stop();
    }

    /// <summary>置顶状态每拍做廉价样式检查，可能被其他置顶窗口遮挡时每 5 秒做一次完整可见性探测</summary>
    private void PeriodicTopmostCheck()
    {
        if (!_cfg.Topmost || _activeClockRule != null || _layerHidden || !Visible || _menuOpen) return;
        if (!Native.IsTopmost(Handle))
        {
            _lastTopmostProbeAt = DateTime.MinValue;
            EnsureTopmost();
            return;
        }
        DateTime now = DateTime.UtcNow;
        if ((now - _lastTopmostProbeAt).TotalSeconds < 5) return;
        _lastTopmostProbeAt = now;
        EnsureTopmost();
    }

    /// <summary>每帧推进量：逐字模式按「字数 × 单字毫秒」换算，否则用固定缓动步长</summary>
    private float NoticeProgressStep()
    {
        var rule = _activeClockRule ?? _lastRule;
        if (rule == null || !rule.CharByChar) return 0.045f;
        string text = rule.Text ?? "";
        float totalMs = Math.Max(200f, text.Length * JsonMini.Clamp(rule.CharStepMs, 20, 1000));
        return 33f / totalMs;
    }

    /// <summary>横幅滚动：按设定速度推进，出屏后循环</summary>
    private void AdvanceBanner()
    {
        // 滚动推进交给独立层，速度语义已改为「数值越大越快」
        _bannerWindow?.Step(_noticeProgress);
    }

    /// <summary>循环拉出收回：到点后重播同一条提醒（不重复计触发日期）</summary>
    private void CheckRepeatNotice()
    {
        if (_pauseHidden && !_repeatIsTest) return;
        DateTime now = GetDisplayNow();
        // 测试循环不受「当天关闭/临时关闭配置」影响（暂停时测试会临时显示时钟）；正式循环才按关闭状态中止
        if (!_repeatIsTest && (_cfg.DisabledForDate.Date == now.Date || _cfg.TemporaryDisabledUntil > DateTime.Now))
        {
            _repeatNoticeAt = DateTime.MinValue;
            return;
        }
        if (_lastRule == null || _activeClockRule != null) return;
        if (!_lastRule.RepeatNotice)
        {
            _repeatNoticeAt = DateTime.MinValue;
            return;
        }
        if (_repeatNoticeAt == DateTime.MinValue) return;
        if (DateTime.Now < _repeatNoticeAt) return;
        // 规则被删掉、改成不循环或被禁用后，不再自动重播
        if (!_cfg.ClockRules.Contains(_lastRule))
        {
            _repeatNoticeAt = DateTime.MinValue;
            ConfigStore.Log("提醒已删除，停止重复播放");
            return;
        }
        if (!_repeatIsTest && _lastRule.RepeatMode == ClockRepeatMode.Disabled)
        {
            _repeatNoticeAt = DateTime.MinValue;
            ConfigStore.Log("提醒已禁用，停止重复播放");
            return;
        }
        _repeatNoticeAt = DateTime.MinValue;
        StartClockRule(_lastRule, isTest: _repeatIsTest);
    }

    private void UpdateMouseAvoidance()
    {
        if (_pauseHidden || _layerHidden || !Visible) return;
        if (_activeClockRule != null || !Native.GetCursorPos(out var cursor)) return;
        var point = new Point(cursor.X, cursor.Y);

        // 还原之后必须先「离开再进入」，否则鼠标停在原处会在展开瞬间再次触发折叠…
        if (!_avoidCompact && !_avoidCanvasActive && _avoidRearmPending && !Bounds.Contains(point))
            _avoidRearmPending = false;

        if (_avoidCompact)
        {
            Rectangle tile = new(_avoidTileScreenLocation, new Size(_avoidTileSize, _avoidTileSize));
            bool inside = tile.Contains(point);
            if (inside)
                _avoidHideAfter = DateTime.Now.AddSeconds(_cfg.MouseAvoidanceDelaySeconds);
            if (!_cfg.MouseAvoidance || (!inside && DateTime.Now >= _avoidHideAfter))
            {
                _avoidCompact = false;
                _avoidCanvasActive = false;
                _avoidUnfolding = false;
                _avoidProgress = 0f;
                Bounds = new Rectangle(_baseLocation, new Size(_avoidBaseWidth, _avoidBaseHeight));
                if (_resizeDeferred) { _resizeDeferred = false; RecalcSize(); _baseLocation = Location; }
                _avoidRearmPending = true;
                _forceRedraw = true;
                RenderFrame(); // 还原后必须立即重绘，否则分层表面停留在折叠方块
            }
            return;
        }

        if (_avoidCanvasActive && !_cfg.MouseAvoidance && !_avoidUnfolding)
        {
            BeginAvoidUnfold();
            return;
        }

        if (!_avoidCanvasActive && !_avoidCompact && !_avoidRearmPending && _cfg.MouseAvoidance && Bounds.Contains(point))
        {
            _baseLocation = Location;
            _avoidBaseWidth = Width;
            _avoidBaseHeight = Height;
            var wa = WorkingArea();
            int roomRight = Math.Max(0, wa.Right - (_baseLocation.X + _avoidBaseWidth));
            int roomLeft = Math.Max(0, _baseLocation.X - wa.Left);
            int roomUp = Math.Max(0, _baseLocation.Y - wa.Top);
            int roomDown = Math.Max(0, wa.Bottom - (_baseLocation.Y + _avoidBaseHeight));
            Rectangle screenBounds = Screen.AllScreens[JsonMini.Clamp(_cfg.ScreenIndex, 0, Screen.AllScreens.Length - 1)].Bounds;
            bool rightHalf = _baseLocation.X + _avoidBaseWidth / 2 >= screenBounds.Left + screenBounds.Width / 2;
            bool upperHalf = _baseLocation.Y + _avoidBaseHeight / 2 < screenBounds.Top + screenBounds.Height / 2;
            // 不用元组（net40 无 System.ValueTuple），改用四个布尔表达同一方向
            bool firstRight = !upperHalf;
            bool firstUp = !rightHalf;
            bool secondRight = !firstRight;
            bool secondUp = !firstUp;
            int SpaceTo(bool right, bool up) => Math.Min(right ? roomRight : roomLeft, up ? roomUp : roomDown);
            int desiredTileSize = JsonMini.Clamp(_cfg.MouseAvoidanceTileSize, AppConfig.TileSizeMin, AppConfig.TileSizeMax);
            int firstSpace = SpaceTo(firstRight, firstUp);
            int secondSpace = SpaceTo(secondRight, secondUp);
            bool useFirst = firstSpace >= desiredTileSize || firstSpace >= secondSpace;
            bool dirRight = useFirst ? firstRight : secondRight;
            bool dirUp = useFirst ? firstUp : secondUp;
            _avoidTileSize = Math.Max(1, Math.Min(desiredTileSize, SpaceTo(dirRight, dirUp)));
            int tileScreenX = dirRight ? _baseLocation.X + _avoidBaseWidth : _baseLocation.X - _avoidTileSize;
            int tileScreenY = dirUp ? _baseLocation.Y - _avoidTileSize : _baseLocation.Y + _avoidBaseHeight;
            _avoidTileScreenLocation = new Point(tileScreenX, tileScreenY);
            _avoidHideAfter = DateTime.Now.AddSeconds(_cfg.MouseAvoidanceDelaySeconds);
            // 折叠也走一遍动画：以前是瞬间跳到小方块，展开却有动画，同一次交互两种观感
            BeginAvoidAnimation(unfolding: false);
        }

    }

    private void BeginAvoidUnfold()
    {
        BeginAvoidAnimation(unfolding: true);
    }

    /// <summary>躲避动画的画布准备：时钟与折叠方块都在同一张画布上，进度 0=完整时钟、1=折叠方块</summary>
    private void BeginAvoidAnimation(bool unfolding)
    {
        int canvasX = Math.Min(_baseLocation.X, _avoidTileScreenLocation.X);
        int canvasY = Math.Min(_baseLocation.Y, _avoidTileScreenLocation.Y);
        int canvasRight = Math.Max(_baseLocation.X + _avoidBaseWidth, _avoidTileScreenLocation.X + _avoidTileSize);
        int canvasBottom = Math.Max(_baseLocation.Y + _avoidBaseHeight, _avoidTileScreenLocation.Y + _avoidTileSize);
        _avoidSourceX = _baseLocation.X - canvasX;
        _avoidSourceY = _baseLocation.Y - canvasY;
        _avoidTileX = _avoidTileScreenLocation.X - canvasX;
        _avoidTileY = _avoidTileScreenLocation.Y - canvasY;
        _avoidCompact = false;
        _avoidCanvasActive = true;
        _avoidUnfolding = unfolding;
        _avoidProgress = unfolding ? 1f : 0f;
        Bounds = new Rectangle(canvasX, canvasY, canvasRight - canvasX, canvasBottom - canvasY);
        _forceRedraw = true;
        UpdateMotionTimer();
        RenderFrame();
    }

    private void RenderFrame()
    {
        try
        {
            RenderFrameCore();
        }
        catch (Exception ex)
        {
            // 单帧绘制异常不能让画面卡死在上一帧：标记重画，下一拍重试
            _forceRedraw = true;
            if ((DateTime.Now - _lastRenderErrorAt).TotalSeconds > 30)
            {
                _lastRenderErrorAt = DateTime.Now;
                ConfigStore.Log("绘制失败，已重试：" + ex.Message);
            }
        }
    }

    private void RenderFrameCore()
    {
        if (!IsHandleCreated) return;
        string text = FormatText(GetDisplayNow());
        bool textChanged = text != _lastText;
        if (!textChanged && !_forceRedraw) return;
        // 文本变宽（如 9→10、日期 9日→10日、秒数进位）时必须同步重算窗口尺寸，否则右侧会被裁切
        if (textChanged) RecalcSize();
        _lastText = text;
        _forceRedraw = false;

        int w = Math.Max(ClientSize.Width, 1);
        int h = Math.Max(ClientSize.Height, 1);

        // 复用同一块画布，避免每帧新建位图造成 GC 抖动和瞬时内存峰值
        if (_buffer == null || _buffer.Width != w || _buffer.Height != h)
        {
            _buffer?.Dispose();
            _buffer = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        }
        var bmp = _buffer;
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.Clear(Color.Transparent);
            // 防烧屏微偏移：整体内容平移 1~2px，背景填充外扩同样幅度避免出现透明缝；
            // 躲避折叠/动画期间不偏移，避免贴边的折叠方块被画布边缘裁掉一条
            if (_cfg.PixelShiftEnabled && !_avoidCompact && !_avoidCanvasActive) g.TranslateTransform(_shiftX, _shiftY);

            if (_avoidCompact)
            {
                DrawFoldedTile(g, 0, 0, _avoidTileSize, 1f);
            }
            else if (_avoidCanvasActive)
            {
                var source = new Rectangle(_avoidSourceX, _avoidSourceY, _avoidBaseWidth, _avoidBaseHeight);
                float t = _avoidProgress * _avoidProgress * (3f - 2f * _avoidProgress);
                using (var clip = CreateWipePath(source, t,
                    _avoidTileX < _avoidSourceX, _avoidTileY < _avoidSourceY))
                {
                    var state = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    // 动画期间也要画时钟本体，否则展开时先看到一块没有数字的空白矩形
                    DrawClockContent(g, source, drawTime: true);
                    g.Restore(state);
                }
                DrawFoldedTile(g, _avoidTileX, _avoidTileY, _avoidTileSize, t);
            }
            else
            {
                DrawClockContent(g, new Rectangle(0, 0, w, h));
            }
        }

        PushLayered(bmp, w, h);
    }

    private void DrawClockContent(Graphics g, Rectangle bounds, bool drawTime = true)
    {
        // 拉出/收回用缓动曲线，起止更柔和，不是匀速硬推
        float eased = _noticeProgress * _noticeProgress * (3f - 2f * _noticeProgress);
        Color bg = _cfg.BackgroundColor;
        if (bg.A > 0)
        {
            using var bgBrush = new SolidBrush(bg);
            int bgX = bounds.X, bgY = bounds.Y, bgW = bounds.Width, bgH = bounds.Height;
            if (_activeClockRule != null && _activeClockRule.BannerScroll != true)
            {
                // 常规提醒拉出/收回期间，窗口已经扩展到整个面板；这里只先铺时钟本体，
                // 面板背景交给 DrawNoticePanel 按 reveal 裁剪绘制，避免背景整块瞬间出现。
                bgX += _noticeClockOffset;
                bgY += _noticeClockOffsetY;
                bgW = _noticeBaseWidth;
                bgH = _noticeBaseHeight;
            }
            // 外扩 3px：防烧屏平移后四周不露出缝隙
            g.FillRectangle(bgBrush, bgX - 3, bgY - 3, bgW + 6, bgH + 6);
        }

        if (drawTime && _activeClockRule != null)
        {
            var state = g.Save();
            g.TranslateTransform(0, _noticeClockOffsetY);
            DrawClockText(g, bounds);
            g.Restore(state);
        }
        else if (drawTime)
        {
            DrawClockText(g, bounds);
        }

        if (_activeClockRule != null) DrawNoticePanel(g, bounds, eased, bg);
    }

    /// <summary>提醒面板：按方向（左右 / 上下 / 横幅滚动）绘制，支持逐字拉出与自动换行</summary>
    private void DrawNoticePanel(Graphics g, Rectangle bounds, float eased, Color bg)
    {
        var rule = _activeClockRule;
        string text = rule?.Text ?? "";
        int canvasX = _noticeClockOffset;

        if (rule?.BannerScroll == true)
        {
            // 整屏横幅由 BannerWindow 独立绘制，主窗口不再参与…
            return;
        }

        int visibleW = (int)Math.Round(_noticePanelWidth * eased);
        int visibleH = (int)Math.Round(_noticePanelHeight * eased);

        Rectangle panel;
        Rectangle reveal;
        if (_noticeDir == NoticeDirection.Up)
        {
            panel = new Rectangle(bounds.X, bounds.Y, bounds.Width, _noticePanelHeight);
            reveal = new Rectangle(panel.X, panel.Bottom - visibleH, panel.Width, visibleH);
        }
        else if (_noticeDir == NoticeDirection.Down)
        {
            panel = new Rectangle(bounds.X, bounds.Y + _noticeBaseHeight, bounds.Width, _noticePanelHeight);
            reveal = new Rectangle(panel.X, panel.Y, panel.Width, visibleH);
        }
        else
        {
            panel = _noticeFromLeft
                ? new Rectangle(bounds.X, bounds.Y, _noticePanelWidth, _noticePanelHeight)
                : new Rectangle(bounds.X + canvasX + _noticeBaseWidth, bounds.Y, _noticePanelWidth, _noticePanelHeight);
            reveal = _noticeFromLeft
                ? new Rectangle(panel.Right - visibleW, panel.Y, visibleW, panel.Height)
                : new Rectangle(panel.X, panel.Y, visibleW, panel.Height);
        }

        if (reveal.Width <= 0 || reveal.Height <= 0) return;
        var st = g.Save();
        g.SetClip(reveal, CombineMode.Intersect);
        if (bg.A > 0)
        {
            using var panelBrush = new SolidBrush(bg);
            g.FillRectangle(panelBrush, panel);
        }
        DrawNoticeText(g, text, panel, eased);
        g.Restore(st);
    }

    /// <summary>在面板内绘制提醒文字：使用预警好的换行与行宽（逐字裁剪 / 描边，均居中）</summary>
    private void DrawNoticeText(Graphics g, string text, Rectangle panel, float eased)
    {
        var rule = _activeClockRule;
        bool charByChar = rule?.CharByChar == true;
        int contentWidth = Math.Max(1, panel.Width - _pad * 2 - _cfg.OutlineWidth * 2);
        // 裁剪区域应对应文字整体可绘制范围（含描边余量），不能用已减去描边的内容宽度
        int clipBaseWidth = Math.Max(1, panel.Width - _pad * 2);
        int textClipWidth = charByChar
            ? (int)Math.Round(clipBaseWidth * Math.Min(1f, eased * 1.4f))
            : panel.Width;
        var st = g.Save();
        if (charByChar && textClipWidth > 0)
            g.SetClip(new Rectangle(panel.X + _pad, panel.Y, Math.Max(1, textClipWidth), panel.Height), CombineMode.Intersect);

        var lines = _noticeWrappedLines;
        if (lines == null || lines.Count == 0)
        {
            lines = new System.Collections.Generic.List<string> { text ?? "" };
            _noticeLineWidths = new System.Collections.Generic.List<float> {
                g.MeasureString(text ?? "", _noticeFont, PointF.Empty, StringFormat.GenericTypographic).Width
            };
        }
        float lineH = _noticeFont.GetHeight() + 4;
        float totalH = lineH * lines.Count;
        float y = panel.Y + Math.Max(_pad, (panel.Height - totalH) / 2f);
        using var brush = new SolidBrush(_noticeTextColor);
        Pen? outlinePen = _cfg.OutlineWidth > 0
            ? new Pen(_cfg.OutlineColor, _cfg.OutlineWidth * 2f) { LineJoin = LineJoin.Round }
            : null;
        try
        {
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                float lineW = i < _noticeLineWidths.Count
                    ? _noticeLineWidths[i]
                    : g.MeasureString(line, _noticeFont, PointF.Empty, StringFormat.GenericTypographic).Width;
                float x = panel.X + Math.Max(_pad, (panel.Width - lineW) / 2f);
                if (outlinePen != null)
                {
                    using var path = new GraphicsPath();
                    path.AddString(line, _noticeFont.FontFamily, (int)_noticeFont.Style, _noticeFont.Size,
                        new PointF(x, y), StringFormat.GenericTypographic);
                    g.DrawPath(outlinePen, path);
                }
                g.DrawString(line, _noticeFont, brush, x, y, StringFormat.GenericTypographic);
                y += lineH;
            }
        }
        finally { outlinePen?.Dispose(); }
        g.Restore(st);
    }

    private void DrawClockText(Graphics g, Rectangle bounds)
    {
        int canvasOffsetX = _activeClockRule != null ? _noticeClockOffset : 0;
        // 时钟自身可用的绘制宽度（提醒面板展开时只占原来的那一块，不参与对齐）
        float areaWidth = (_activeClockRule != null ? _noticeBaseWidth : bounds.Width) - _pad * 2;
        float x = bounds.X + canvasOffsetX + _pad;
        DateTime now = GetDisplayNow();
        // 垂直方向也按可用高度居中：窗口被拉大（自定义尺寸/字号变大）后文字不会贴在顶部
        float areaHeight = (_activeClockRule != null ? _noticeBaseHeight : bounds.Height) - _pad * 2;

        TextAlignMode clockAlign = _cfg.ClockTextAlign;
        TextAlignMode dateAlign = _cfg.DateTextAlign;
        string time = FormatTimeOnly(now);
        string date = _cfg.ShowDate ? FormatDateOnly(now) : string.Empty;

        // 上下侧：时间与年月日分两行绘制，年月日字号更小，各自按自己的对齐方式
        if (date.Length > 0 && (_cfg.DatePosition == DatePosition.Top || _cfg.DatePosition == DatePosition.Bottom))
        {
            float contentH = _dateFont.GetHeight() + DateGap + _font.GetHeight();
            float y = bounds.Y + _pad + Math.Max(0f, (areaHeight - contentH) / 2f);
            if (_cfg.DatePosition == DatePosition.Top)
            {
                DrawTextLine(g, date, _dateFont, x, areaWidth, dateAlign, y);
                DrawTextLine(g, time, _font, x, areaWidth, clockAlign, y + _dateFont.GetHeight() + DateGap);
            }
            else
            {
                DrawTextLine(g, time, _font, x, areaWidth, clockAlign, y);
                DrawTextLine(g, date, _dateFont, x, areaWidth, dateAlign, y + _font.GetHeight() + DateGap);
            }
            return;
        }

        // 左右侧：先各自按设定对齐；若独立对齐会重叠或颠倒顺序，则退回为一个整体按时钟对齐、日期紧邻时钟
        if (date.Length > 0)
        {
            SizeF timeSz = g.MeasureString(time, _font, PointF.Empty, StringFormat.GenericTypographic);
            SizeF dateSz = g.MeasureString(date, _dateFont, PointF.Empty, StringFormat.GenericTypographic);
            float blockWidth = timeSz.Width + DateHorizontalGap + dateSz.Width;
            float timeX = AlignX(x, areaWidth, timeSz.Width, clockAlign);
            float dateX = AlignX(x, areaWidth, dateSz.Width, dateAlign);
            float lineH = Math.Max(_font.GetHeight(), _dateFont.GetHeight());
            float y = bounds.Y + _pad + Math.Max(0f, (areaHeight - lineH) / 2f);
            float dateY = y + (_font.GetHeight() - _dateFont.GetHeight());
            float blockX = AlignX(x, areaWidth, blockWidth, clockAlign);

            if (_cfg.DatePosition == DatePosition.Left)
            {
                if (dateX + dateSz.Width + DateHorizontalGap > timeX)
                {
                    dateX = blockX;
                    timeX = blockX + dateSz.Width + DateHorizontalGap;
                }
                DrawTextLine(g, date, _dateFont, dateX, dateSz.Width, TextAlignMode.Left, dateY);
                DrawTextLine(g, time, _font, timeX, timeSz.Width, TextAlignMode.Left, y);
            }
            else
            {
                if (timeX + timeSz.Width + DateHorizontalGap > dateX)
                {
                    timeX = blockX;
                    dateX = blockX + timeSz.Width + DateHorizontalGap;
                }
                DrawTextLine(g, time, _font, timeX, timeSz.Width, TextAlignMode.Left, y);
                DrawTextLine(g, date, _dateFont, dateX, dateSz.Width, TextAlignMode.Left, dateY);
            }
            return;
        }

        float singleH = _font.GetHeight();
        float singleY = bounds.Y + _pad + Math.Max(0f, (areaHeight - singleH) / 2f);
        DrawTextLine(g, FormatText(now), _font, x, areaWidth, clockAlign, singleY);
    }

    private static float AlignX(float x, float areaWidth, float contentWidth, TextAlignMode align)
    {
        if (align == TextAlignMode.Center) return x + Math.Max(0f, (areaWidth - contentWidth) / 2f);
        if (align == TextAlignMode.Right) return x + Math.Max(0f, areaWidth - contentWidth);
        return x;
    }

    /// <summary>绘制单行文字：在 [x, x+areaWidth] 内按对齐方式定位…</summary>
    private void DrawTextLine(Graphics g, string text, Font font, float x, float areaWidth, TextAlignMode align, float y)
    {
        if (string.IsNullOrEmpty(text)) return;
        float drawX = x;
        if (align != TextAlignMode.Left)
        {
            SizeF sz = g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
            float free = areaWidth - sz.Width;
            if (free > 0) drawX = align == TextAlignMode.Center ? x + free / 2f : x + free;
        }
        if (_cfg.OutlineWidth > 0)
        {
            using var path = new GraphicsPath();
            path.AddString(text, font.FontFamily, (int)font.Style, font.Size,
                new PointF(drawX, y), StringFormat.GenericTypographic);
            using var pen = new Pen(_cfg.OutlineColor, _cfg.OutlineWidth * 2f)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
            g.DrawPath(pen, path);
        }
        using var brush = new SolidBrush(_cfg.TextColor);
        g.DrawString(text, font, brush, drawX, y, StringFormat.GenericTypographic);
    }

    private static GraphicsPath CreateWipePath(Rectangle source, float progress, bool attachLeft, bool attachTop)
    {
        var path = new GraphicsPath();
        float limit = 2f * (1f - JsonMini.Clamp(progress, 0f, 1f));
        var polygon = new System.Collections.Generic.List<PointF>
        {
            new(source.Left, source.Top), new(source.Right, source.Top),
            new(source.Right, source.Bottom), new(source.Left, source.Bottom),
        };
        var clipped = new System.Collections.Generic.List<PointF>();
        for (int i = 0; i < polygon.Count; i++)
        {
            PointF current = polygon[i];
            PointF previous = polygon[(i + polygon.Count - 1) % polygon.Count];
            float currentX = attachLeft ? (current.X - source.Left) / source.Width : (source.Right - current.X) / source.Width;
            float currentY = attachTop ? (current.Y - source.Top) / source.Height : (source.Bottom - current.Y) / source.Height;
            float previousX = attachLeft ? (previous.X - source.Left) / source.Width : (source.Right - previous.X) / source.Width;
            float previousY = attachTop ? (previous.Y - source.Top) / source.Height : (source.Bottom - previous.Y) / source.Height;
            float currentValue = limit - currentX - currentY;
            float previousValue = limit - previousX - previousY;
            bool currentInside = currentValue >= 0f;
            bool previousInside = previousValue >= 0f;
            if (currentInside != previousInside)
            {
                float fraction = previousValue / (previousValue - currentValue);
                clipped.Add(new PointF(previous.X + (current.X - previous.X) * fraction,
                    previous.Y + (current.Y - previous.Y) * fraction));
            }
            if (currentInside) clipped.Add(current);
        }
        if (clipped.Count >= 3) path.AddPolygon(clipped.ToArray());
        return path;
    }

    private void DrawFoldedTile(Graphics g, int x, int y, int size, float progress)
    {
        int alpha = JsonMini.Clamp((int)(255 * progress), 0, 255);
        Color tileColor = _cfg.BackgroundColor;
        if (alpha > 0)
        {
            // 跟随主面板背景色：只按折叠进度与背景不透明度缩放 alpha，避免浅色主题下黑底黑字
            int fillAlpha = _cfg.BgAlpha > 0 ? _cfg.BgAlpha * 255 / 100 : 255;
            using var tileBrush = new SolidBrush(Color.FromArgb(alpha * fillAlpha / 255, tileColor.R, tileColor.G, tileColor.B));
            g.FillRectangle(tileBrush, x, y, size, size);
        }
        if (alpha == 0) return;

        DateTime now = GetDisplayNow();
        // 块太小的时候不画时间，避免糊成一团
        if (size >= 44)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            string compact = now.ToString(_cfg.Use24Hour ? "HH" : "h", ci) + "\n" + now.ToString("mm", ci);
            using var tileFont = new Font(_font.FontFamily, Math.Max(8f, size / 3.2f), FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.FromArgb(alpha, _cfg.TextColor));
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(compact, tileFont, textBrush, new RectangleF(x, y, size, size), format);
        }

        float junctionX = _avoidTileX < _avoidSourceX ? _avoidSourceX : _avoidSourceX + _avoidBaseWidth;
        float junctionY = _avoidTileY < _avoidSourceY ? _avoidSourceY : _avoidSourceY + _avoidBaseHeight;
        int luminance = (299 * tileColor.R + 587 * tileColor.G + 114 * tileColor.B) / 1000;
        Color crossBase = luminance > 150 ? Color.Black : Color.White;
        using var crossPen = new Pen(Color.FromArgb(Math.Min(alpha, 100), crossBase), 1f);
        g.DrawLine(crossPen, junctionX - 5, junctionY, junctionX + 5, junctionY);
        g.DrawLine(crossPen, junctionX, junctionY - 5, junctionX, junctionY + 5);
    }

    /// <summary>通过 UpdateLayeredWindow 推送预乘 alpha…</summary>
    private void PushLayered(Bitmap bmp, int w, int h)
    {
        Premultiply(bmp);
        // 屏 DC 与内存 DC 全程复用，只有位图内容每帧更新
        if (_screenDc == IntPtr.Zero) _screenDc = Native.GetDC(IntPtr.Zero);
        if (_memDc == IntPtr.Zero) _memDc = Native.CreateCompatibleDC(_screenDc);
        if (_screenDc == IntPtr.Zero || _memDc == IntPtr.Zero) return;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;
        try
        {
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            oldObj = Native.SelectObject(_memDc, hBitmap);
            var dst = new Native.POINT(Left, Top);
            var size = new Native.SIZE(w, h);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION
            {
                BlendOp = Native.AC_SRC_OVER,
                SourceConstantAlpha = (byte)(_cfg.Opacity * 255 / 100),
                AlphaFormat = Native.AC_SRC_ALPHA,
            };
            bool ok = Native.UpdateLayeredWindow(Handle, _screenDc, ref dst, ref size, _memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            if (!ok) DebugLog("UpdateLayeredWindow failed err=" + Marshal.GetLastWin32Error() +
                " size=" + w + "x" + h + " dst=(" + Left + "," + Top + ")");
        }
        finally
        {
            if (oldObj != IntPtr.Zero) Native.SelectObject(_memDc, oldObj);
            if (hBitmap != IntPtr.Zero) Native.DeleteObject(hBitmap);
        }
    }

    /// <summary>GDI+ 位图是 straight alpha…</summary>
    private static unsafe void Premultiply(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            byte* p = (byte*)data.Scan0;
            int count = bmp.Width * bmp.Height;
            for (int i = 0; i < count; i++)
            {
                byte b = p[0], g = p[1], r = p[2], a = p[3];
                if (a == 0) { p[0] = p[1] = p[2] = 0; }
                else if (a < 255)
                {
                    p[0] = (byte)(b * a / 255);
                    p[1] = (byte)(g * a / 255);
                    p[2] = (byte)(r * a / 255);
                }
                p += 4;
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    // 尺寸与位置

    /// <summary>按文字测量结果自适应窗口尺寸；支持自定义宽高与整体缩放</summary>
    public void RecalcSize()
    {
        DateTime now = GetDisplayNow();
        var sf = StringFormat.GenericTypographic;
        _pad = _cfg.OutlineWidth + 6;

        string timeText = FormatTimeOnly(now);
        string dateText = _cfg.ShowDate ? FormatDateOnly(now) : string.Empty;
        SizeF timeSz = _measureGfx.MeasureString(timeText, _font, PointF.Empty, sf);
        int w = (int)Math.Ceiling(timeSz.Width) + _pad * 2;
        int h = (int)Math.Ceiling(timeSz.Height) + _pad * 2;

        if (dateText.Length > 0)
        {
            SizeF dateSz = _measureGfx.MeasureString(dateText, _dateFont, PointF.Empty, sf);
            if (_cfg.DatePosition == DatePosition.Top || _cfg.DatePosition == DatePosition.Bottom)
            {
                // 两行独立排版：时间行高 + 间距 + 日期行高
                w = (int)Math.Ceiling(Math.Max(timeSz.Width, dateSz.Width)) + _pad * 2;
                h = (int)Math.Ceiling(_font.GetHeight() + DateGap + _dateFont.GetHeight()) + _pad * 2;
            }
            else
            {
                // 左右侧同一行：时间宽 + 水平间距 + 日期宽
                w = (int)Math.Ceiling(timeSz.Width + DateHorizontalGap + dateSz.Width) + _pad * 2;
                h = (int)Math.Ceiling(Math.Max(_font.GetHeight(), _dateFont.GetHeight())) + _pad * 2;
            }
        }

        // 自定义宽高作为「下限」：文字变大时窗口自动跟着涨，避免文字溢出或挤偏
        if (_cfg.WindowWidth > 0) w = Math.Max(_cfg.WindowWidth, w);
        if (_cfg.WindowHeight > 0) h = Math.Max(_cfg.WindowHeight, h);
        // Beta：纯背景尺寸（0=自适应），文字更大时仍自动扩张
        if (_cfg.PlainBgWidth > 0) w = Math.Max(_cfg.PlainBgWidth, w);
        if (_cfg.PlainBgHeight > 0) h = Math.Max(_cfg.PlainBgHeight, h);
        w = Math.Max(w, 60);
        h = Math.Max(h, 24);

        // 提醒面板展开/收回期间不改窗口尺寸，避免覆盖面板
        if (_activeClockRule != null || _noticeClosing)
        {
            // 不修改当前面板的基准宽高；结束后统一重算并恢复窗口几何
            _resizeDeferred = true;
            return;
        }
        // 鼠标躲避折叠/展开期间不改窗口尺寸，等还原后再按最新外观重算
        if (_avoidCanvasActive || _avoidCompact || _avoidUnfolding)
        {
            _resizeDeferred = true;
            return;
        }

        if (w != Width || h != Height)
        {
            Size = new Size(w, h);
            _forceRedraw = true;
        }
        _resizeDeferred = false;
        if (IsHandleCreated) ApplyPosition(false);
    }

    private Rectangle WorkingArea()
    {
        var screens = Screen.AllScreens;
        int idx = _cfg.ScreenIndex;
        if (idx < 0 || idx >= screens.Length) { idx = 0; _cfg.ScreenIndex = 0; }
        return screens[idx].WorkingArea;
    }

    /// <summary>所有显示器工作区的并集，仅用于拖动时允许窗口跨屏移动</summary>
    private Rectangle VirtualWorkingArea()
    {
        var screens = Screen.AllScreens;
        if (screens.Length == 0) return WorkingArea();
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var s in screens)
        {
            var wa = s.WorkingArea;
            left = Math.Min(left, wa.Left);
            top = Math.Min(top, wa.Top);
            right = Math.Max(right, wa.Right);
            bottom = Math.Max(bottom, wa.Bottom);
        }
        return new Rectangle(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    /// <summary>按四角预设或自定义坐标定位窗口，并防止越出可视区</summary>
    public void ApplyPosition(bool save)
    {
        if (!IsHandleCreated) return;
        // 提醒/躲避动画期间位置先记入配置，等回到基准尺寸后再真正应用，避免打乱面板基准
        if (_activeClockRule != null || _noticeClosing || _avoidCanvasActive || _avoidCompact || _avoidUnfolding)
        {
            _resizeDeferred = true;
            if (save) ConfigStore.Save(_cfg);
            return;
        }
        Point oldPosition = Location;
        var wa = WorkingArea();
        int x, y;
        switch (_cfg.Position)
        {
            case PositionPreset.TopLeft: x = wa.X + CornerMargin; y = wa.Y + CornerMargin; break;
            case PositionPreset.TopRight: x = wa.Right - Width - CornerMargin; y = wa.Y + CornerMargin; break;
            case PositionPreset.BottomLeft: x = wa.X + CornerMargin; y = wa.Bottom - Height - CornerMargin; break;
            case PositionPreset.BottomRight: x = wa.Right - Width - CornerMargin; y = wa.Bottom - Height - CornerMargin; break;
            default:
                // 默认位置：屏幕右上偏内（1920×1080 上即 1600,80）
                x = _cfg.WindowX != AppConfig.WindowCoordUnset ? _cfg.WindowX : wa.Right - 320;
                y = _cfg.WindowY != AppConfig.WindowCoordUnset ? _cfg.WindowY : wa.Top + 80;
                break;
        }
        if (_cfg.AllowOffscreenText)
        {
            // 允许文字出界，但窗口底边不得越过工作区：否则会盖住任务栏上的「开始」按钮…
            x = JsonMini.Clamp(x, wa.Left - Width + 40, wa.Right - 40);
            y = JsonMini.Clamp(y, wa.Top - Height + 16, Math.Max(wa.Top, wa.Bottom - Height));
        }
        else
        {
            x = JsonMini.Clamp(x, wa.Left, Math.Max(wa.Left, wa.Right - Width - 4));
            y = JsonMini.Clamp(y, wa.Top, Math.Max(wa.Top, wa.Bottom - Height - 4));
        }

        Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0,
            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        _cfg.WindowX = x;
        _cfg.WindowY = y;
        if (save && oldPosition != new Point(x, y))
            ConfigStore.Log("时钟位置改变：(" + x + "," + y + ")");
        if (save) ConfigStore.Save(_cfg);
    }

    // 拖动与吸附（穿透关闭时）

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_activeClockRule != null && _activeClockRule.BannerScroll != true) return;
        if (_avoidCanvasActive || _avoidCompact) _avoidHideAfter = DateTime.Now.AddSeconds(_cfg.MouseAvoidanceDelaySeconds);
        if (e.Button == MouseButtons.Left && !_cfg.MousePierce)
        {
            _dragging = true;
            Point screenPoint = PointToScreen(e.Location);
            if (_avoidCompact)
                _dragOffset = new Point(screenPoint.X - _avoidTileScreenLocation.X, screenPoint.Y - _avoidTileScreenLocation.Y);
            else if (_avoidCanvasActive)
                _dragOffset = new Point(screenPoint.X - (Left + _avoidSourceX), screenPoint.Y - (Top + _avoidSourceY));
            else _dragOffset = e.Location;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        Point p = PointToScreen(e.Location);
        if (_avoidCompact)
        {
            var waCompact = VirtualWorkingArea();
            int tileX = JsonMini.Clamp(p.X - _dragOffset.X, waCompact.Left, Math.Max(waCompact.Left, waCompact.Right - _avoidTileSize));
            int tileY = JsonMini.Clamp(p.Y - _dragOffset.Y, waCompact.Top, Math.Max(waCompact.Top, waCompact.Bottom - _avoidTileSize));
            int dx = tileX - _avoidTileScreenLocation.X;
            int dy = tileY - _avoidTileScreenLocation.Y;
            _avoidTileScreenLocation = new Point(tileX, tileY);
            _baseLocation = new Point(_baseLocation.X + dx, _baseLocation.Y + dy);
            Native.SetWindowPos(Handle, IntPtr.Zero, tileX, tileY, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            _avoidHideAfter = DateTime.Now.AddSeconds(_cfg.MouseAvoidanceDelaySeconds);
            _forceRedraw = true;
            RenderFrame();
            return;
        }
        int x = p.X - _dragOffset.X;
        int y = p.Y - _dragOffset.Y;
        int canvasX = _avoidCanvasActive ? x - _avoidSourceX : x;
        int canvasY = _avoidCanvasActive ? y - _avoidSourceY : y;

        var wa = VirtualWorkingArea();
        if (_avoidCanvasActive)
        {
            canvasX = JsonMini.Clamp(canvasX, wa.Left, Math.Max(wa.Left, wa.Right - Width));
            canvasY = JsonMini.Clamp(canvasY, wa.Top, Math.Max(wa.Top, wa.Bottom - Height));
            x = canvasX + _avoidSourceX;
            y = canvasY + _avoidSourceY;
        }
        else if (!_cfg.AllowOffscreenText)
        {
            x = JsonMini.Clamp(x, wa.Left, Math.Max(wa.Left, wa.Right - Width));
            y = JsonMini.Clamp(y, wa.Top, Math.Max(wa.Top, wa.Bottom - Height));
        }
        else
        {
            // 允许文字出界时也守住底边，避免拖到任务栏上盖住「开始」按钮
            x = JsonMini.Clamp(x, wa.Left - Width + 40, Math.Max(wa.Left, wa.Right - 40));
            y = JsonMini.Clamp(y, wa.Top - Height + 16, Math.Max(wa.Top, wa.Bottom - Height));
        }
        if (!_avoidCanvasActive && !_cfg.AllowOffscreenText)
        {
            if (Math.Abs(x - wa.Left) < SnapDistance) x = wa.Left;
            if (Math.Abs(y - wa.Top) < SnapDistance) y = wa.Top;
            if (Math.Abs(wa.Right - (x + Width)) < SnapDistance) x = wa.Right - Width;
            if (Math.Abs(wa.Bottom - (y + Height)) < SnapDistance) y = wa.Bottom - Height;
            if (x < wa.Left) x = wa.Left;
            if (x > wa.Right - Width) x = wa.Right - Width;
            if (y < wa.Top) y = wa.Top;
            if (y > wa.Bottom - Height) y = wa.Bottom - Height;
        }

        if (_avoidCanvasActive)
        {
            _baseLocation = new Point(x, y);
            Native.SetWindowPos(Handle, IntPtr.Zero, canvasX, canvasY, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            _forceRedraw = true;
            RenderFrame();
        }
        else
        {
            Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            if (_activeClockRule?.BannerScroll == true && _bannerWindow != null)
            {
                // 带始终贴着时钟的上沿或下沿，时钟移动时跟着走；跨屏时同步整条横幅
                _baseLocation = new Point(x, y);
                int bandH = _bannerBandHeight > 0 ? _bannerBandHeight : _bannerWindow.Height;
                var screenObj = Screen.FromPoint(new Point(x + Width / 2, y + Height / 2));
                var screenRect = screenObj.Bounds;
                if (_bannerBandRect.X != screenRect.Left || _bannerBandRect.Width != screenRect.Width)
                {
                    RefreshActiveBannerStyle();
                }
                else
                {
                    var screenWa = screenObj.WorkingArea;
                    int bandTop = _bannerBandAbove ? y - bandH : y + Height;
                    bandTop = JsonMini.Clamp(bandTop, screenWa.Top, Math.Max(screenWa.Top, screenWa.Bottom - bandH));
                    _bannerBandRect = new Rectangle(screenRect.Left, bandTop, screenRect.Width, bandH);
                    _bannerWindow.MoveBand(_bannerBandRect);
                }
            }
        }
    }

    /// <summary>拖动/应用坐标后同步配置中的屏幕索引，避免后续工作区按旧屏计算</summary>
    private void SyncScreenIndex(Point location, Size size)
    {
        var screens = Screen.AllScreens;
        if (screens.Length == 0) return;
        var center = new Point(location.X + size.Width / 2, location.Y + size.Height / 2);
        var screen = Screen.FromPoint(center);
        for (int i = 0; i < screens.Length; i++)
        {
            if (screens[i].DeviceName == screen.DeviceName) { _cfg.ScreenIndex = i; break; }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && _dragging)
        {
            _dragging = false;
            // 拖动后视为自定义位置，坐标实时持久化
            _cfg.Position = PositionPreset.None;
            _cfg.WindowX = _avoidCanvasActive || _avoidCompact ? _baseLocation.X : Left;
            _cfg.WindowY = _avoidCanvasActive || _avoidCompact ? _baseLocation.Y : Top;
            if (!(_avoidCanvasActive || _avoidCompact)) _baseLocation = new Point(_cfg.WindowX, _cfg.WindowY);
            SyncScreenIndex(new Point(_cfg.WindowX, _cfg.WindowY),
                _avoidCanvasActive || _avoidCompact ? new Size(_avoidBaseWidth, _avoidBaseHeight) : Size);
            ConfigStore.Save(_cfg);
            ConfigStore.Log("时钟位置改变：(" + _cfg.WindowX + "," + _cfg.WindowY + ")");
        }
        else if (e.Button == MouseButtons.Right && !_cfg.MousePierce)
        {
            ShowContextMenu();
        }
    }

    // 右键菜单（仅穿透关闭时呼出）

    // 复用同一个 ContextMenuStrip：不能在关闭事件里 Dispose…
    private ContextMenuStrip? _menu;
    private ToolStripMenuItem? _pierceItem, _avoidItem;
    private bool _menuOpen;

    // 托盘图标：鼠标穿透开启或临时关闭期间出现 ----------------…
    private NotifyIcon? _tray;
    private Bitmap? _trayBitmap;
    private IntPtr _trayIconHandle = IntPtr.Zero;

    private void EnsureMenu()
    {
        if (_menu != null) return;
        _menu = new ContextMenuStrip();
        _menu.ShowImageMargin = false;
        // 时钟窗口是置顶+分层窗口：菜单若与时钟重叠，前几项会被时钟自己盖住（看不见也点不到）
        _menu.Opened += (s, e) =>
        {
            _menuOpen = true;
            // 时钟是 TOPMOST 分层窗：菜单自身不置顶就会被时钟压住
            if (_menu.IsHandleCreated)
                Native.SetWindowPos(_menu.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        };
        _menu.Closed += (s, e) => { _menuOpen = false; };
        // 无论从时钟本体还是托盘图标呼出，打开前都同步一次勾选状态
        _menu.Opening += (s, e) =>
        {
            if (_pierceItem != null) _pierceItem.Checked = _cfg.MousePierce;
            if (_avoidItem != null) _avoidItem.Checked = _cfg.MouseAvoidance;
            if (_resumeItem != null) _resumeItem.Enabled = _pauseHidden;
        };
        _pierceItem = CheckItem("鼠标穿透", _cfg.MousePierce, () => ApplyPierce(!_cfg.MousePierce));
        _avoidItem = CheckItem("鼠标躲避", _cfg.MouseAvoidance, () => ApplyMouseAvoidance(!_cfg.MouseAvoidance));
        _menu.Items.Add(_pierceItem);
        _menu.Items.Add(_avoidItem);
        _menu.Items.Add("设置", null, (s, e) => ShowSettings());
        // Beta：直接定位到 exe 所在目录，便于放 userdata 音频…
        _menu.Items.Add("打开资源管理器文件夹", null, (s, e) => OpenExeFolder());
        _menu.Items.Add("临时关闭十分钟", null, (s, e) => SetClockPause(TimeSpan.FromMinutes(10)));
        _menu.Items.Add("临时关闭一百二十分钟", null, (s, e) => SetClockPause(TimeSpan.FromMinutes(120)));
        _resumeItem = new ToolStripMenuItem("立即恢复显示", null, (s, e) => RestoreFromPause());
        _resumeItem.Enabled = false;
        _menu.Items.Add(_resumeItem);
        _menu.Items.Add("当天关闭", null, (s, e) => { _cfg.DisabledForDate = GetDisplayNow().Date; ConfigStore.Save(_cfg); });
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出程序", null, (s, e) => CleanExit());
    }

    /// <summary>打开 exe 所在目录（资源管理器）</summary>
    private void OpenExeFolder()
    {
        try
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "\"" + dir + "\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            ConfigStore.Log("打开资源管理器文件夹失败：" + ex.Message);
        }
    }

    /// <summary>临时关闭：隐藏时钟并保留托盘图标，到点自动恢复</summary>
    private void SetClockPause(TimeSpan duration)
    {
        _cfg.TemporaryDisabledUntil = DateTime.Now.Add(duration);
        ConfigStore.Save(_cfg);
        StartPauseHide();
    }

    private void StartPauseHide()
    {
        if (_cfg.TemporaryDisabledUntil <= DateTime.Now) { RestoreFromPause(); return; }
        FinishNoticeImmediately(interrupted: true);
        _pendingRules.Clear();
        _repeatNoticeAt = DateTime.MinValue;
        // 折叠/画布状态会改窗口尺寸，先回到基准位置再隐藏
        if (_avoidCompact || _avoidCanvasActive || _avoidUnfolding)
        {
            _avoidCompact = false;
            _avoidCanvasActive = false;
            _avoidUnfolding = false;
            _avoidRearmPending = false;
            if (_avoidBaseWidth > 0 && _avoidBaseHeight > 0)
                Bounds = new Rectangle(_baseLocation, new Size(_avoidBaseWidth, _avoidBaseHeight));
            if (_resizeDeferred) { _resizeDeferred = false; RecalcSize(); _baseLocation = Location; }
        }
        _pauseHidden = true;
        if (Visible) Hide();
        EndFullscreenSession();
        _motionTimer.Stop();
        if (_resumeItem != null) _resumeItem.Enabled = true;
        UpdateTrayText();
        UpdateTrayIcon();
        ConfigStore.Log("临时关闭：直到 " + _cfg.TemporaryDisabledUntil.ToString("yyyy-MM-dd HH:mm"));
    }

    /// <summary>恢复默认后立即解除临时关闭状态，不等下一轮看门狗</summary>
    public void ApplyResetRuntimeState()
    {
        if (_pauseHidden && _cfg.TemporaryDisabledUntil <= DateTime.Now) RestoreFromPause();
    }

    private void RestoreFromPause()
    {
        bool was = _pauseHidden;
        _pauseHidden = false;
        _pauseTestVisible = false;
        _cfg.TemporaryDisabledUntil = DateTime.MinValue;
        ConfigStore.Save(_cfg);
        if (_resumeItem != null) _resumeItem.Enabled = false;
        if (was)
        {
            _layerHidden = false;
            if (!Visible) Show();
            EvaluateLayering();
            EnsureTopmost();
            _forceRedraw = true;
            RenderFrame();
            if (_layerHidden) ConfigStore.Log("临时关闭结束，但当前仍在全屏遮挡，继续隐藏");
            else ConfigStore.Log("临时关闭结束：时钟恢复显示");
            UpdateMotionTimer();
        }
        UpdateTrayText();
        UpdateTrayIcon();
    }

    private void UpdateTrayText()
    {
        if (_tray == null) return;
        try
        {
            if (_pauseHidden && _cfg.TemporaryDisabledUntil > DateTime.Now)
            {
                int mins = Math.Max(1, (int)Math.Ceiling((_cfg.TemporaryDisabledUntil - DateTime.Now).TotalMinutes));
                _tray.Text = "Timedis-bate（临时关闭，剩余 " + mins + " 分钟）";
            }
            else
            {
                _tray.Text = "Timedis-bate";
            }
        }
        catch { }
    }

    private void ShowContextMenu()
    {
        EnsureMenu();
        // 每次显示前刷新勾选状态（配置可能被命令行/设置面板修改）
        if (_pierceItem != null) _pierceItem.Checked = _cfg.MousePierce;
        if (_avoidItem != null) _avoidItem.Checked = _cfg.MouseAvoidance;
        // 一律摆到时钟外侧：菜单矩形与时钟矩形不重叠，置顶的时钟就压不到它
        _menu!.Show(MenuAnchorOutside(_menu.GetPreferredSize(Size.Empty)));
        // 主窗口为「分层窗口 + 置顶」时，ContextMenuStrip…
        try
        {
            if (_menu.IsHandleCreated) SetForegroundWindow(_menu.Handle);
        }
        catch { /* 激活失败不阻塞菜单显示 */ }
    }

    /// <summary>计算菜单摆放位置：优先时钟右侧，其次左侧、下方，最后上方…</summary>
    private Point MenuAnchorOutside(Size menuSize)
    {
        Rectangle b = Bounds;
        Rectangle wa = Screen.FromRectangle(b).WorkingArea;
        const int Gap = 4;
        int x = b.Right + Gap;
        int y = b.Top;
        if (x + menuSize.Width > wa.Right)
        {
            if (b.Left - Gap - menuSize.Width >= wa.Left)
                x = b.Left - Gap - menuSize.Width;
            else if (b.Bottom + Gap + menuSize.Height <= wa.Bottom)
            {
                x = b.Left;
                y = b.Bottom + Gap;
            }
            else
            {
                x = b.Left;
                y = b.Top - Gap - menuSize.Height;
            }
        }
        x = Math.Max(wa.Left, Math.Min(x, wa.Right - menuSize.Width));
        y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - menuSize.Height));
        return new Point(x, y);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>按配置挂/摘托盘图标：鼠标穿透开启或临时关闭期间存在</summary>
    private void UpdateTrayIcon()
    {
        try
        {
            // 托盘图标：鼠标穿透时存在（时钟点不到，托盘是唯一入口）；临时关闭期间也保留，否则没有任何恢复入口
            if (_cfg.MousePierce || _pauseHidden)
            {
                EnsureMenu();
                if (_tray == null)
                {
                    _tray = new NotifyIcon
                    {
                        Icon = BuildTrayIcon(),
                        Text = "Timedis-bate",
                        Visible = true,
                        ContextMenuStrip = _menu,
                    };
                    ConfigStore.Log("托盘图标：已显示（鼠标穿透或临时关闭）");
                }
                else
                {
                    _tray.Visible = true;
                }
            }
            else if (_tray != null)
            {
                // 不保留隐藏的 NotifyIcon 对象：直接释放，确保任务栏通知区里不残留
                DisposeTrayIcon();
                ConfigStore.Log("托盘图标：已隐藏（未穿透且无临时关闭）");
            }
        }
        catch (Exception ex)
        {
            ConfigStore.Log("托盘图标创建失败：" + ex.Message);
        }
    }

    /// <summary>运行时画一个 32×32 表盘图标（仓库不带 ico 资源，避免额外二进制文件）</summary>
    private Icon BuildTrayIcon()
    {
        if (_trayBitmap == null || _trayIconHandle == IntPtr.Zero)
        {
            _trayBitmap?.Dispose();
            _trayBitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(_trayBitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush body = new SolidBrush(Color.FromArgb(255, 28, 28, 28)))
                    g.FillEllipse(body, 1, 1, 30, 30);
                using (Pen ring = new Pen(Color.FromArgb(255, 240, 240, 240), 3f))
                    g.DrawEllipse(ring, 3, 3, 26, 26);
                using (Pen hand = new Pen(Color.White, 2.5f))
                {
                    g.DrawLine(hand, 16f, 16f, 16f, 7f);
                    g.DrawLine(hand, 16f, 16f, 22f, 20f);
                }
                g.FillEllipse(Brushes.White, 14.5f, 14.5f, 3f, 3f);
            }
            IntPtr handle = _trayBitmap.GetHicon();
            if (_trayIconHandle != IntPtr.Zero) DestroyIcon(_trayIconHandle);
            _trayIconHandle = handle;
        }
        return Icon.FromHandle(_trayIconHandle);
    }

    private void DisposeTrayIcon()
    {
        if (_tray != null)
        {
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            _tray = null;
        }
        if (_trayIconHandle != IntPtr.Zero)
        {
            DestroyIcon(_trayIconHandle);
            _trayIconHandle = IntPtr.Zero;
        }
        _trayBitmap?.Dispose();
        _trayBitmap = null;
    }

    private static ToolStripMenuItem CheckItem(string text, bool check, Action onClick)
    {
        var item = new ToolStripMenuItem(text) { Checked = check };
        item.Click += (s, e) => onClick();
        return item;
    }

    // 设置应用（实时生效 + 持久化）

    /// <summary>横幅播放中若改了外观/字号/透明度，按当前配置重算尺寸与样式，不重新开始滚动</summary>
    private void RefreshActiveBannerStyle()
    {
        if (_activeClockRule?.BannerScroll != true || _bannerWindow == null || _bannerWindow.IsDisposed) return;
        var rule = _activeClockRule;
        var screenObj = Screen.FromPoint(new Point(
            _baseLocation.X + Math.Max(1, Width) / 2,
            _baseLocation.Y + Math.Max(1, Height) / 2));
        var screen = screenObj.Bounds;
        var workingArea = screenObj.WorkingArea;
        int w = Math.Max(240, screen.Width);
        SetNoticeFont(FitNoticeFont(rule.Text, w - _pad * 2 - _cfg.OutlineWidth * 2));
        SizeF sz = _measureGfx.MeasureString(rule.Text, _noticeFont, PointF.Empty, StringFormat.GenericTypographic);
        CacheSingleNoticeLine(rule.Text ?? "", sz);
        _bannerTextWidth = (int)Math.Ceiling(sz.Width);
        int bannerH = JsonMini.Clamp((int)Math.Ceiling(sz.Height) + 4 + _cfg.OutlineWidth * 2, 24,
                                     Math.Max(24, workingArea.Height - 24));
        _bannerBandHeight = bannerH;
        _noticePanelWidth = w;
        _noticePanelHeight = bannerH;
        int clockY = _baseLocation.Y;
        bool above = clockY - bannerH >= workingArea.Top;
        int bandTop = above ? clockY - bannerH : clockY + Math.Max(1, Height);
        bandTop = JsonMini.Clamp(bandTop, workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - bannerH));
        _bannerBandAbove = above;
        _bannerBandRect = new Rectangle(screen.Left, bandTop, screen.Width, bannerH);
        _noticeTextColor = _cfg.TextColor;
        int pxPerSec = 20 + JsonMini.Clamp(rule.BannerSpeedMs, 16, 500) / 2;
        _bannerWindow.AnchorBottom = above;
        _bannerWindow.RefreshStyle(rule.Text ?? "", _noticeFont, _cfg.TextColor, _cfg.BackgroundColor, _cfg.OutlineColor,
            _cfg.OutlineWidth, _bannerBandRect, rule.BannerRightToLeft, pxPerSec, _cfg.Opacity);
    }

    private void RebuildFont()
    {
        if (_noticeFontOwned) { try { _noticeFont?.Dispose(); } catch { } }
        _noticeFontOwned = false;
        _font?.Dispose();
        _dateFont?.Dispose();
        string name = _cfg.FontName;
        bool ok = false;
        foreach (var f in FontFamily.Families)
        {
            if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) { ok = true; break; }
        }
        if (!ok) name = "Microsoft YaHei UI";
        FontStyle style = _cfg.FontBold ? FontStyle.Bold : FontStyle.Regular;
        // 窗口缩放与字号等比联动：实际字号 = 基准字号 × 缩放%
        float effSize = _cfg.FontSize * _cfg.WindowScalePercent / 100f;
        _font = new Font(name, effSize, style, GraphicsUnit.Pixel);
        // 年月日使用更小的字号，跟随主字号与缩放联动
        _dateFont = new Font(name, Math.Max(10f, effSize * DateFontScale), style, GraphicsUnit.Pixel);
        _noticeFont = _font;
        _noticeFontOwned = false;
    }

    public void ApplyPierce(bool on)
    {
        _cfg.MousePierce = on;
        if (on) _cfg.MouseAvoidance = false;
        ConfigStore.Log("设置变更：鼠标穿透=" + on + "，鼠标躲避=" + _cfg.MouseAvoidance);
        UpdatePierceStyle();
        ConfigStore.Save(_cfg);
        UpdateTrayIcon();
        SyncSettings();
    }

    public void ApplyMouseAvoidance(bool on)
    {
        _cfg.MouseAvoidance = on;
        if (!on) _avoidRearmPending = false;
        if (on) _cfg.MousePierce = false;
        ConfigStore.Log("设置变更：鼠标躲避=" + on + "，鼠标穿透=" + _cfg.MousePierce);
        UpdatePierceStyle();
        UpdateMotionTimer();
        ConfigStore.Save(_cfg);
        UpdateTrayIcon();
        SyncSettings();
    }

    private void UpdatePierceStyle()
    {
        if (!IsHandleCreated) return;
        int old = Native.GetWindowLongEx(Handle);
        int style = old | Native.WS_EX_LAYERED;
        if (_cfg.MousePierce) style |= Native.WS_EX_TRANSPARENT;
        else style &= ~Native.WS_EX_TRANSPARENT;
        if (style == old) return;
        Native.SetWindowLongEx(Handle, style);
        // 改扩展样式不需要重算窗体框架
        Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER |
            Native.SWP_NOACTIVATE);
    }

    public void ApplyTopmost(bool on, bool save = true, bool log = true)
    {
        _cfg.Topmost = on;
        // 同步基类属性：CreateParams 只在建窗时读取 TopMost…
        if (TopMost != on) TopMost = on;
        // 启动时也走这里，但那是还原配置而不是“用户改了设置”，不写日志免得每次启动都留一条噪声
        if (log) ConfigStore.Log("设置变更：始终置顶=" + on);
        if (IsHandleCreated)
        {
            Native.SetWindowPos(Handle, on ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST,
                0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
        if (save) ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplySeconds(bool on)
    {
        _cfg.ShowSeconds = on;
        ConfigStore.Log("设置变更：显示秒数=" + on);
        UpdateTickInterval();
        RecalcSize();
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void Apply24Hour(bool on)
    {
        _cfg.Use24Hour = on;
        // AM/PM 与 24 小时制解耦：切到 24 小时制只是忽略该开关…
        ConfigStore.Log("设置变更：24小时制=" + on + "，显示AM/PM=" + _cfg.ShowAmPm);
        RecalcSize();
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplyOpacity(int value)
    {
        _cfg.Opacity = JsonMini.Clamp(value, 10, 100);
        ConfigStore.Log("设置变更：窗口及躲避方块不透明度=" + _cfg.Opacity + "%");
        RefreshActiveBannerStyle();
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplyFontSize(int px)
    {
        _cfg.FontSize = JsonMini.Clamp(px, 12, 288);
        ConfigStore.Log("设置变更：字体大小=" + _cfg.FontSize);
        RebuildFont();
        RecalcSize();
        RefreshActiveBannerStyle();
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplyAppearance()
    {
        ConfigStore.Log("设置变更：外观参数");
        RebuildFont();
        RecalcSize();
        RefreshActiveBannerStyle();
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Save(_cfg);
    }

    public void ApplyPreset(PositionPreset preset)
    {
        _cfg.Position = preset;
        ConfigStore.Log("设置变更：时钟位置预设=" + preset);
        ApplyPosition(true);
    }

    private void ApplyPresetIndex(int idx)
    {
        PositionPreset p = idx switch
        {
            0 => PositionPreset.TopLeft,
            1 => PositionPreset.TopRight,
            2 => PositionPreset.BottomLeft,
            _ => PositionPreset.BottomRight,
        };
        ApplyPreset(p);
    }

    public void ApplyCustomPosition(int x, int y)
    {
        _cfg.Position = PositionPreset.None;
        _cfg.WindowX = x;
        _cfg.WindowY = y;
        SyncScreenIndex(new Point(x, y), Size);
        ApplyPosition(true);
        ConfigStore.Save(_cfg);
    }

    public void ApplyScreen(int index)
    {
        var screens = Screen.AllScreens;
        if (index < 0 || index >= screens.Length) index = 0;
        _cfg.ScreenIndex = index;
        ApplyPosition(true);
        SyncSettings();
    }

    public void ApplyAutoStart(bool on)
    {
        _cfg.AutoStart = on;
        AutoStart.SetEnabled(on);
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    private void VerifyAutoStart()
    {
        try
        {
            bool enabled = AutoStart.IsEnabled();
            if (_cfg.AutoStart && !enabled)
            {
                AutoStart.SetEnabled(true);
                if (!AutoStart.IsEnabled()) ConfigStore.Log("开机自启没有设置成功，可能被系统策略禁止");
            }
            else if (!_cfg.AutoStart && enabled) AutoStart.SetEnabled(false);
        }
        catch { /* 自启校验失败不影响主功能 */ }
    }

    private void SyncSettings() => _settingsForm?.RefreshFromConfig();

    // 设置面板

    /// <summary>命令行打开设置：先让消息处理快速返回，再在 UI 消息循环里构造设置窗体</summary>
    private void ScheduleShowSettings()
    {
        if (IsDisposed) return;
        try
        {
            if (IsHandleCreated) BeginInvoke(new Action(ShowSettings));
            else ShowSettings();
        }
        catch (InvalidOperationException)
        {
            if (!IsDisposed) ShowSettings();
        }
    }

    public void ShowSettings()
    {
        try
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(this);
                _settingsForm.FormClosed += (s, e) => _settingsForm = null;
            }
            _settingsForm.TopMost = true;
            if (!_settingsForm.Visible) _settingsForm.Show();
            _settingsForm.BringToFront();
            _settingsForm.Activate();
            if (_settingsForm.IsHandleCreated) SetForegroundWindow(_settingsForm.Handle);
        }
        catch (Exception ex)
        {
            ConfigStore.Log("设置窗口打开失败：" + ex);
            MessageBox.Show("设置窗口打开失败，请查看 data time-bate\\log.txt。\n" + ex.Message,
                "Timedis-bate", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
