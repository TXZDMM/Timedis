using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
            // 断档自愈：睡眠/消息泵卡住后画面会停在旧时间
            if (prev != DateTime.MinValue && (now - prev).TotalMilliseconds > Math.Max(3000, _timer.Interval * 3))
            {
                _forceRedraw = true;
                UpdateTickInterval();
                ConfigStore.Log("刷新延迟 " + (int)(now - prev).TotalSeconds + " 秒，已重新刷新");
            }
            CheckClockRules(); RenderFrame(); AlignTickToBoundary();
        };
        // 30fps 足够顺滑，CPU/GPU 占用比 60fps 明显更低
        _motionTimer = new System.Windows.Forms.Timer { Interval = 33 };
        _motionTimer.Tick += (s, e) => AnimateOverlays();
        _calibrationTimer = new System.Windows.Forms.Timer { Interval = CalibrationOkInterval };
        _calibrationTimer.Tick += (s, e) => RefreshTimeCalibration();
        // 插拔投影仪/改分辨率后重新校验屏幕与坐标，避免窗口落在已消失的屏幕上
        _displayChangedHandler = (s, e) => { try { BeginInvoke((Action)HandleDisplayChanged); } catch { } };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += _displayChangedHandler;
        // 睡眠唤醒 / 系统时间校正：立即重画并对齐下一次唤醒
        _powerHandler = (object? s, Microsoft.Win32.PowerModeChangedEventArgs e) => { try { BeginInvoke((Action)(() => { _forceRedraw = true; UpdateTickInterval(); RenderFrame(); EnsureTopmost(); })); } catch { } };
        Microsoft.Win32.SystemEvents.PowerModeChanged += _powerHandler;
        _timeChangedHandler = (object? s, EventArgs e) => { try { BeginInvoke((Action)(() => { _forceRedraw = true; UpdateTickInterval(); RenderFrame(); })); } catch { } };
        Microsoft.Win32.SystemEvents.TimeChanged += _timeChangedHandler;
        _watchTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        _watchTimer.Tick += (s, e) => ClockWatchdog();
        _watchTimer.Start();
        // OLED 防烧屏：低频（默认 60 秒）微偏移，不参与任何轮询
        _pixelShiftTimer = new System.Windows.Forms.Timer { Interval = JsonMini.Clamp(_cfg.PixelShiftIntervalSeconds, 20, 300) * 1000 };
        _pixelShiftTimer.Tick += (s, e) => UpdatePixelShift();
        ApplyPixelShiftSettings();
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
            return;
        }
        _exiting = true;
        base.OnFormClosing(e);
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
            // 同一校准源的在途请求不重复发；换了模式或服务器则作废旧请求后重发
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
        FinishNoticeImmediately();
        _pendingRules.Clear();
        StartClockRule(rule, isTest: true);
    }

    private void StartClockRule(ClockRule rule, bool isTest)
    {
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

        // 方向：优先按配置方向
        bool fromLeft = _cfg.ClockNoticeFromLeft;
        int roomLeft = Math.Max(0, _baseLocation.X - workingArea.Left);
        int roomRight = Math.Max(0, workingArea.Right - (_baseLocation.X + _noticeBaseWidth));
        int preferred = fromLeft ? roomLeft : roomRight;
        int opposite = fromLeft ? roomRight : roomLeft;
        if (preferred < _noticeBaseWidth && opposite > preferred) fromLeft = !fromLeft;
        _noticeFromLeft = fromLeft;

        // 面板可用空间：移动时钟时用整屏，否则只用时钟这一侧的剩余空间
        int available = _cfg.NoticeMovesClock
            ? Math.Max(1, workingArea.Width - _noticeBaseWidth - 8)
            : Math.Max(1, fromLeft ? roomLeft : roomRight);

        // 文字放不下时先自动缩小字号，保证提醒内容完整可见
        SetNoticeFont(FitNoticeFont(rule.Text, Math.Max(1, available - _pad * 2 - _cfg.OutlineWidth * 2)));
        SizeF noticeSize = _measureGfx.MeasureString(rule.Text, _noticeFont, PointF.Empty, StringFormat.GenericTypographic);
        int wantedPanel = (int)Math.Ceiling(noticeSize.Width) + _pad * 2 + _cfg.OutlineWidth * 2;
        int maxPanel = Math.Max(1, available);
        int minPanel = Math.Min(_noticeBaseWidth, maxPanel);
        _noticePanelWidth = Math.Min(Math.Max(minPanel, wantedPanel), maxPanel);

        // 字号已缩到下限仍放不下时，绘制端会裁掉末尾：以前是静默裁切，用户以为文字丢了
        int fitContentWidth = Math.Max(1, _noticePanelWidth - _pad * 2 - _cfg.OutlineWidth * 2);
        if (noticeSize.Width > fitContentWidth + 1)
            ConfigStore.Log("提醒文字过长：已缩到最小字号仍超出面板宽度，末尾会被裁切，请精简文字");

        _noticeProgress = 0f;
        _noticeClosing = false;
        _noticeTextColor = _cfg.TextColor;
        _activeClockRule = rule;
        _noticeUntil = GetDisplayNow().AddSeconds(Math.Max(1, rule.DisplaySeconds));

        // 面板从时钟侧边拉出：窗口临时加宽一个面板宽度，保证面板落在窗口内而不是被裁掉
        int totalWidth = _noticeBaseWidth + _noticePanelWidth;
        int x = _noticeFromLeft ? _baseLocation.X - _noticePanelWidth : _baseLocation.X;
        if (_cfg.NoticeMovesClock)
        {
            // 时钟与面板作为一个整体在屏幕内平移；不能再把时钟按原坐标反推回去，否则面板会被窗口/屏幕裁切或压住时钟
            x = JsonMini.Clamp(x, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - totalWidth));
        }
        _noticeClockOffset = _noticeFromLeft ? _noticePanelWidth : 0;
        Bounds = new Rectangle(new Point(x, _baseLocation.Y), new Size(totalWidth, _noticeBaseHeight));
        if (rule.PlaySound) System.Media.SystemSounds.Exclamation.Play();
        ConfigStore.Log((isTest ? "提醒测试" : "提醒触发") + "：" + rule.Text);
        _forceRedraw = true;
        _timer.Interval = 250;
        UpdateMotionTimer();
        RenderFrame();
    }

    /// <summary>立即结束提醒并恢复基准尺寸（测试、退出时使用）</summary>
    private void FinishNoticeImmediately()
    {
        bool wasActive = _activeClockRule != null || _noticeClosing;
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
        if (_pauseTestVisible)
        {
            _pauseTestVisible = false;
            if (_pauseHidden && _cfg.TemporaryDisabledUntil > DateTime.Now && Visible) Hide();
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

    private void SetNoticeFont(Font font)
    {
        if (_noticeFont == font) return;
        if (_noticeFontOwned) { try { _noticeFont?.Dispose(); } catch { } }
        _noticeFont = font;
        _noticeFontOwned = font != _font;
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
        if (_activeClockRule != null && _noticeClosing)
        {
            // 收回动画：与拉出同一条缓动曲线，反向播放
            _noticeProgress = Math.Max(0f, _noticeProgress - 0.045f);
            _forceRedraw = true;
            if (_noticeProgress <= 0f) FinishNoticeImmediately();
        }
        else if (_activeClockRule != null)
        {
            _noticeProgress = Math.Min(1f, _noticeProgress + 0.045f);
            _forceRedraw = true;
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

    /// <summary>只有提醒动画期间才需要 30fps；仅开启鼠标躲避待机时用 200ms 低频探测光标，否则直接停表</summary>
    private void UpdateMotionTimer()
    {
        bool animating = _noticeClosing || _avoidCanvasActive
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

    private void UpdateMouseAvoidance()
    {
        if (_pauseHidden) return;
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
                RenderFrame();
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
            Bounds = new Rectangle(_avoidTileScreenLocation, new Size(_avoidTileSize, _avoidTileSize));
            _avoidCanvasActive = false;
            _avoidCompact = true;
            _avoidUnfolding = false;
            _avoidProgress = 1f;
            _avoidHideAfter = DateTime.Now.AddSeconds(_cfg.MouseAvoidanceDelaySeconds);
            _forceRedraw = true;
        }

    }

    private void BeginAvoidUnfold()
    {
        int canvasX = Math.Min(_baseLocation.X, _avoidTileScreenLocation.X);
        int canvasY = Math.Min(_baseLocation.Y, _avoidTileScreenLocation.Y);
        int canvasRight = Math.Max(_baseLocation.X + _avoidBaseWidth, _avoidTileScreenLocation.X + _avoidTileSize);
        int canvasBottom = Math.Max(_baseLocation.Y + _avoidBaseHeight, _avoidTileScreenLocation.Y + _avoidTileSize);
        _avoidSourceX = _baseLocation.X - canvasX;
        _avoidSourceY = _baseLocation.Y - canvasY;
        _avoidTileX = _avoidTileScreenLocation.X - canvasX;
        _avoidTileY = _avoidTileScreenLocation.Y - canvasY;
        Bounds = new Rectangle(canvasX, canvasY, canvasRight - canvasX, canvasBottom - canvasY);
        _avoidCompact = false;
        _avoidCanvasActive = true;
        _avoidUnfolding = true;
        _avoidProgress = 1f;
        _forceRedraw = true;
        UpdateMotionTimer();
    }

    private void RenderFrame()
    {
        try { RenderFrameCore(); }
        catch (Exception ex)
        {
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
                    DrawClockContent(g, source, drawTime: false);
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
        float easedProgress = _noticeProgress * _noticeProgress * (3f - 2f * _noticeProgress);
        int panelVisibleWidth = _activeClockRule == null ? 0 : (int)Math.Round(_noticePanelWidth * easedProgress);
        int canvasOffsetX = _activeClockRule != null ? _noticeClockOffset : 0;
        Color bg = _cfg.BackgroundColor;
        if (bg.A > 0)
        {
            using var bgBrush = new SolidBrush(bg);
            // 外扩 3px：防烧屏平移后四周不露出缝隙
            g.FillRectangle(bgBrush, bounds.X + canvasOffsetX - 3, bounds.Y - 3,
                (_activeClockRule != null ? _noticeBaseWidth : bounds.Width) + 6,
                (_activeClockRule != null ? _noticeBaseHeight : bounds.Height) + 6);
        }

        if (drawTime) DrawClockText(g, bounds);

        if (_activeClockRule != null)
        {
            RectangleF panelBounds = _noticeFromLeft
                ? new RectangleF(bounds.X, bounds.Y, _noticePanelWidth, _noticeBaseHeight)
                : new RectangleF(bounds.X + canvasOffsetX + _noticeBaseWidth, bounds.Y, _noticePanelWidth, _noticeBaseHeight);
            Rectangle reveal = _noticeFromLeft
                ? new Rectangle((int)panelBounds.Right - panelVisibleWidth, (int)panelBounds.Top, panelVisibleWidth, (int)panelBounds.Height)
                : new Rectangle((int)panelBounds.Left, (int)panelBounds.Top, panelVisibleWidth, (int)panelBounds.Height);
            GraphicsState state = g.Save();
            g.SetClip(reveal, CombineMode.Intersect);
            if (bg.A > 0 && panelVisibleWidth > 0)
            {
                using var panelBrush = new SolidBrush(bg);
                g.FillRectangle(panelBrush, panelBounds);
            }
            SizeF noticeSize = g.MeasureString(_activeClockRule.Text, _noticeFont);
            float nx = panelBounds.X + Math.Max(_pad, (panelBounds.Width - noticeSize.Width) / 2f);
            float ny = panelBounds.Y + Math.Max(_pad, (panelBounds.Height - noticeSize.Height) / 2f);
            if (_cfg.OutlineWidth > 0)
            {
                using var path = new GraphicsPath();
                path.AddString(_activeClockRule.Text, _noticeFont.FontFamily, (int)_noticeFont.Style, _noticeFont.Size,
                    new PointF(nx, ny), StringFormat.GenericTypographic);
                using var pen = new Pen(_cfg.OutlineColor, _cfg.OutlineWidth * 2f) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
            using var noticeBrush = new SolidBrush(_noticeTextColor);
            g.DrawString(_activeClockRule.Text, _noticeFont, noticeBrush, nx, ny, StringFormat.GenericTypographic);
            g.Restore(state);
        }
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
            using var tileBrush = new SolidBrush(Color.FromArgb(alpha * fillAlpha / 255,
                tileColor.R, tileColor.G, tileColor.B));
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

    /// <summary>5 秒一次的状态自愈：顶层样式被别的程序挤掉时补回，不参与绘制</summary>
    private void ClockWatchdog()
    {
        try
        {
            if (_pauseHidden && DateTime.Now >= _cfg.TemporaryDisabledUntil) { RestoreFromPause(); return; }
            if (_pauseHidden) UpdateTrayText();
            if (IsDisposed || !Visible || !IsHandleCreated || _activeClockRule != null || !_cfg.Topmost) return;
            if (!IsTopmost()) EnsureTopmost();
        }
        catch { }
    }

    private bool IsTopmost() => (Native.GetWindowLongEx(Handle) & 0x00000008) != 0;

    /// <summary>置顶丢失时重新压到顶层：只改 z 序，不动位置尺寸、不抢焦点</summary>
    private void EnsureTopmost()
    {
        if (!_cfg.Topmost || !Visible || !IsHandleCreated || _activeClockRule != null) return;
        if (IsTopmost()) return;
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        ConfigStore.Log("窗口失去置顶，已重新置顶");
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
        if (_activeClockRule != null) return;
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
        else Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0,
            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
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

    // 托盘图标：鼠标穿透开启或临时关闭期间出现 ----------------…
    private NotifyIcon? _tray;
    private Bitmap? _trayBitmap;
    private IntPtr _trayIconHandle = IntPtr.Zero;

    private void EnsureMenu()
    {
        if (_menu != null) return;
        _menu = new ContextMenuStrip();
        _menu.ShowImageMargin = false;
        // 无论从时钟本体还是托盘图标呼出，打开前都同步一次勾选状态
        _menu.Opening += (s, e) =>
        {
            if (_pierceItem != null) _pierceItem.Checked = _cfg.MousePierce;
            if (_avoidItem != null) _avoidItem.Checked = _cfg.MouseAvoidance;
        if (_resumeItem != null) _resumeItem.Enabled = _pauseHidden;
        };
        // 时钟是 TOPMOST 窗口：菜单自身不置顶就会被时钟压住
        _menu.Opened += (s, e) =>
        {
            if (_menu.IsHandleCreated)
                Native.SetWindowPos(_menu.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        };
        _pierceItem = CheckItem("鼠标穿透", _cfg.MousePierce, () => ApplyPierce(!_cfg.MousePierce));
        _avoidItem = CheckItem("鼠标躲避", _cfg.MouseAvoidance, () => ApplyMouseAvoidance(!_cfg.MouseAvoidance));
        _menu.Items.Add(_pierceItem);
        _menu.Items.Add(_avoidItem);
        _menu.Items.Add("设置", null, (s, e) => ShowSettings());
        _menu.Items.Add("临时关闭十分钟", null, (s, e) => SetClockPause(TimeSpan.FromMinutes(10)));
        _menu.Items.Add("临时关闭一百二十分钟", null, (s, e) => SetClockPause(TimeSpan.FromMinutes(120)));
        _resumeItem = new ToolStripMenuItem("立即恢复显示", null, (s, e) => RestoreFromPause());
        _resumeItem.Enabled = false;
        _menu.Items.Add(_resumeItem);
        _menu.Items.Add("当天关闭", null, (s, e) => { _cfg.DisabledForDate = GetDisplayNow().Date; ConfigStore.Save(_cfg); });
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出程序", null, (s, e) => CleanExit());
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
        FinishNoticeImmediately();
        _pendingRules.Clear();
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
            if (!Visible) Show();
            EnsureTopmost();
            _forceRedraw = true;
            RenderFrame();
            UpdateMotionTimer();
            ConfigStore.Log("临时关闭结束：时钟恢复显示");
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
                _tray.Text = "Timedis（临时关闭，剩余 " + mins + " 分钟）";
            }
            else
            {
                _tray.Text = "Timedis";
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
                        Text = "Timedis",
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
        int style = Native.GetWindowLongEx(Handle);
        style |= Native.WS_EX_LAYERED;
        if (_cfg.MousePierce) style |= Native.WS_EX_TRANSPARENT;
        else style &= ~Native.WS_EX_TRANSPARENT;
        Native.SetWindowLongEx(Handle, style);
        Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER |
            Native.SWP_FRAMECHANGED | Native.SWP_NOACTIVATE);
    }

    public void ApplyTopmost(bool on, bool save = true, bool log = true)
    {
        _cfg.Topmost = on;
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
            MessageBox.Show("设置窗口打开失败，请查看 data time\\log.txt。\n" + ex.Message,
                "Timedis", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
