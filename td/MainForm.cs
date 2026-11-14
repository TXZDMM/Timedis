using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Timedis;

/// <summary>
/// 主时钟窗体：无边框、无任务栏图标、分层窗口透明渲染、左右键穿透、防误关。
/// 仅两条合法退出路径：右键菜单「退出程序」与命令行 timedis -exit。
/// </summary>
public class MainForm : Form
{
    private const int SnapDistance = 20;      // 边缘吸附阈值（像素）
    private const int CornerMargin = 10;      // 四角定位边距（像素）
    private const int DateGap = 2;            // 上下侧年月日与时间的行间距（像素）
    private const float DateFontScale = 0.55f; // 年月日字号 = 时间字号 × 该比例
    private static readonly uint CmdMsg = Native.RegisterWindowMessage("TimedisCommandMessage");

    private readonly AppConfig _cfg;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Bitmap _measureBitmap = new(1, 1);
    private readonly Graphics _measureGfx;

    private Bitmap? _buffer;          // 复用的绘制画布
    private Font _font = null!;
    private Font _dateFont = null!;
    private int _pad = 8;
    private string _lastText = "";
    private bool _forceRedraw = true;
    private bool _exiting;
    private bool _dragging;
    private Point _dragOffset;
    private SettingsForm? _settingsForm;
    private ClockRule? _activeClockRule;
    private DateTime _noticeUntil;
    private int _noticeBaseWidth;
    private int _noticePanelWidth;
    private float _noticeProgress;
    private bool _noticeFromLeft;
    private int _noticeClockOffset;   // 时钟区在窗口内的左偏移（拉出时窗口左上可能左移）
    private Point _baseLocation;
    private bool _avoidCanvasActive;
    private bool _avoidCompact;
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
    private readonly System.Windows.Forms.Timer _motionTimer;
    private readonly System.Windows.Forms.Timer _calibrationTimer;
    private Color _noticeTextColor;
    private TimeSpan _clockOffset = TimeSpan.Zero;
    private bool _calibrationInProgress;
    private bool _calibrationMismatchLogged;

    public MainForm()
    {
        _cfg = ConfigStore.Load();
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

        _timer = new System.Windows.Forms.Timer { Interval = 100 };
        _timer.Tick += (s, e) => { CheckClockRules(); RenderFrame(); };
        _motionTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _motionTimer.Tick += (s, e) => AnimateOverlays();
        _calibrationTimer = new System.Windows.Forms.Timer { Interval = 30 * 60 * 1000 };
        _calibrationTimer.Tick += (s, e) => RefreshTimeCalibration();
    }

    public AppConfig Config => _cfg;

    // ---------------- 创建与销毁 ----------------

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
        ApplyPosition(false);
        ApplyTopmost(_cfg.Topmost, save: false);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        EnsureLayered();        // 先为窗口添加 WS_EX_LAYERED（UpdateLayeredWindow 的前置条件）
        RenderFrame();          // 再建立分层渲染内容
        UpdatePierceStyle();    // 再设穿透样式
        if (_cfg.MouseAvoidance) _motionTimer.Start();
        RefreshTimeCalibration();
        _calibrationTimer.Start();
        _timer.Start();
    }

    /// <summary>为窗口添加 WS_EX_LAYERED 扩展样式，UpdateLayeredWindow 的前置条件。</summary>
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

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // 防误关：只有 CleanExit() 置位 _exiting 后才允许真正关闭
        if (!_exiting) { e.Cancel = true; return; }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        _measureGfx.Dispose();
        _measureBitmap.Dispose();
        _font.Dispose();
        _dateFont.Dispose();
    }

    /// <summary>唯一合法退出入口：释放资源后正常退出。</summary>
    public void CleanExit()
    {
        DebugLog("CleanExit called, exiting=" + _exiting);
        if (_exiting) return;
        _exiting = true;
        try { _timer.Stop(); } catch { }
        try { _motionTimer.Stop(); } catch { }
        try { _calibrationTimer.Stop(); } catch { }
        try { ConfigStore.Save(_cfg); } catch { }
        try { _settingsForm?.Close(); } catch { }
        Application.Exit();
    }

    // ---------------- 消息处理（防误关 + 命令行 + 保持置顶） ----------------

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == CmdMsg)
        {
            HandleCommand(m.WParam.ToInt32(), m.LParam);
            return;
        }

        switch (m.Msg)
        {
            case Native.WM_CLOSE:
                // 拦截：任务栏右键关闭 / SendMessage(WM_CLOSE) 等
                if (!_exiting) return;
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
                    var wp = Marshal.PtrToStructure<Native.WINDOWPOS>(m.LParam);
                    wp.flags &= unchecked((uint)~Native.SWP_NOZORDER);
                    wp.hwndInsertAfter = Native.HWND_TOPMOST;
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
                break;
        }
        base.WndProc(ref m);
    }

    // ---------------- 命令行命令处理 ----------------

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
            case Cmd.OpenSettings: ShowSettings(); break;
            case Cmd.TogglePierce: ApplyPierce(ResolveBool(d, _cfg.MousePierce)); break;
            case Cmd.ToggleTopmost: ApplyTopmost(ResolveBool(d, _cfg.Topmost)); break;
            case Cmd.ToggleSeconds: ApplySeconds(ResolveBool(d, _cfg.ShowSeconds)); break;
            case Cmd.SetPosition: ApplyPresetIndex(d); break;
            case Cmd.SetOpacity: ApplyOpacity(d); break;
            case Cmd.SetFontSize: ApplyFontSize(d); break;
            case Cmd.SetAutoStart: ApplyAutoStart(ResolveBool(d, _cfg.AutoStart)); break;
            case Cmd.Toggle24Hour: Apply24Hour(ResolveBool(d, _cfg.Use24Hour)); break;
            case Cmd.SetScreen: ApplyScreen(d); break;
            case Cmd.TestClock: TestFirstClockRule(); break;
            case Cmd.ToggleAvoidance: ApplyMouseAvoidance(ResolveBool(d, _cfg.MouseAvoidance)); break;
            case Cmd.PauseClock:
                if (d < 0) { _cfg.DisabledForDate = DateTime.Today; ConfigStore.Save(_cfg); }
                else SetClockPause(TimeSpan.FromMinutes(d));
                break;
        }
    }

    private static bool ResolveBool(int v, bool current)
        => v == 1 ? true : v == 0 ? false : !current;

    // ---------------- 时间渲染 ----------------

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

    /// <summary>按「年/月/日」勾选组合出日期文字（不合并时间）。</summary>
    private string FormatDateOnly(DateTime t)
        => (_cfg.ShowYear ? t.ToString("yyyy年") : "") +
           (_cfg.ShowMonth ? t.ToString("M月") : "") +
           (_cfg.ShowDay ? t.ToString("d日") : "");

    private string FormatTimeOnly(DateTime t)
    {
        bool use24Hour = _cfg.Use24Hour && !_cfg.ShowAmPm;
        string time = use24Hour
            ? (_cfg.ShowSeconds ? t.ToString("HH:mm:ss") : t.ToString("HH:mm"))
            : (_cfg.ShowSeconds ? t.ToString("h:mm:ss") : t.ToString("h:mm"));
        if (_cfg.ShowAmPm) time += t.ToString(" tt");
        return time;
    }

    private DateTime GetDisplayNow() => DateTime.Now + _clockOffset;

    private void RefreshTimeCalibration()
    {
        if (_cfg.TimeCalibration == TimeCalibrationMode.System)
        {
            _clockOffset = TimeSpan.Zero;
            _forceRedraw = true;
            ConfigStore.Log("时间校准：使用系统时间");
            return;
        }
        if (_calibrationInProgress) return;
        _calibrationInProgress = true;
        string server = _cfg.TimeCalibration == TimeCalibrationMode.DefaultServer
            ? "https://www.google.com/generate_204" : _cfg.TimeServer;
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                TimeSpan offset = TimeCalibration.QueryOffset(server);
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    _calibrationInProgress = false;
                    string selectedServer = _cfg.TimeCalibration == TimeCalibrationMode.DefaultServer
                        ? "https://www.google.com/generate_204" : _cfg.TimeServer;
                    if (_cfg.TimeCalibration != TimeCalibrationMode.System &&
                        string.Equals(server, selectedServer, StringComparison.OrdinalIgnoreCase))
                    {
                        _clockOffset = offset;
                        ConfigStore.Log("时间校准成功：" + server + "，偏差 " + offset.TotalMilliseconds.ToString("0") + "ms");
                        if (_cfg.TimeCalibration == TimeCalibrationMode.DefaultServer && Math.Abs(offset.TotalSeconds) > 1.0 && !_calibrationMismatchLogged)
                        {
                            ConfigStore.Log("发现系统时间和默认校准时间不一致，已按设置项显示对应时间");
                            _calibrationMismatchLogged = true;
                        }
                        _forceRedraw = true;
                        RenderFrame();
                    }
                    else if (_cfg.TimeCalibration != TimeCalibrationMode.System) RefreshTimeCalibration();
                }));
            }
            catch (Exception ex)
            {
                ConfigStore.Log(server + "校准服务器失败，使用Windows系统时间。" + ex.Message);
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke((Action)(() =>
                    {
                        _calibrationInProgress = false;
                        _clockOffset = TimeSpan.Zero;
                        _forceRedraw = true;
                        RenderFrame();
                    }));
            }
        });
    }

    public void TestClockRule(ClockRule rule)
    {
        EndActiveNotice();
        StartClockRule(rule, isTest: true);
    }

    private void StartClockRule(ClockRule rule, bool isTest)
    {
        _noticeBaseWidth = Width;
        _noticeBaseHeight = Height;
        _baseLocation = Location;
        var workingArea = WorkingArea();

        // 方向：优先按配置方向；若该侧放不下面板而另一侧更宽裕，则自动翻转
        bool fromLeft = _cfg.ClockNoticeFromLeft;
        int roomLeft = Math.Max(0, _baseLocation.X - workingArea.Left);
        int roomRight = Math.Max(0, workingArea.Right - (_baseLocation.X + _noticeBaseWidth));
        int preferred = fromLeft ? roomLeft : roomRight;
        int opposite = fromLeft ? roomRight : roomLeft;
        if (preferred < _noticeBaseWidth && opposite > preferred) fromLeft = !fromLeft;
        _noticeFromLeft = fromLeft;

        // 面板宽度按提醒文字实际长度自适应，避免长文本被窗口右边界裁掉
        SizeF noticeSize = _measureGfx.MeasureString(rule.Text, _font, PointF.Empty, StringFormat.GenericTypographic);
        int wantedPanel = (int)Math.Ceiling(noticeSize.Width) + _pad * 2 + _cfg.OutlineWidth * 2;
        _noticePanelWidth = Math.Max(_noticeBaseWidth, wantedPanel);
        int maxPanel = Math.Max(_noticeBaseWidth, workingArea.Width - _noticeBaseWidth - 8);
        _noticePanelWidth = Math.Min(_noticePanelWidth, maxPanel);
        _noticeProgress = 0f;
        _noticeTextColor = _cfg.TextColor;
        _activeClockRule = rule;
        _noticeUntil = GetDisplayNow().AddSeconds(Math.Max(1, rule.DisplaySeconds));

        // 面板从时钟侧边拉出：窗口临时加宽一个面板宽度，保证面板落在窗口内而不是被裁掉
        // 默认时钟不动：面板放不下时只压缩面板，不挪动窗口，避免时钟在屏幕上跳位置
        int totalWidth = _noticeBaseWidth + _noticePanelWidth;
        int x = _noticeFromLeft ? _baseLocation.X - _noticePanelWidth : _baseLocation.X;
        if (!_cfg.NoticeMovesClock)
        {
            int room = _noticeFromLeft
                ? _baseLocation.X - workingArea.Left
                : workingArea.Right - (_baseLocation.X + _noticeBaseWidth);
            int available = Math.Max(0, room);
            if (_noticePanelWidth > available)
            {
                _noticePanelWidth = Math.Max(_noticeBaseWidth, available);
                totalWidth = _noticeBaseWidth + _noticePanelWidth;
                x = _noticeFromLeft ? _baseLocation.X - _noticePanelWidth : _baseLocation.X;
            }
        }
        else
        {
            x = JsonMini.Clamp(x, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - totalWidth));
        }
        _noticeClockOffset = _baseLocation.X - x;
        Bounds = new Rectangle(new Point(x, _baseLocation.Y), new Size(totalWidth, _noticeBaseHeight));
        if (rule.PlaySound) System.Media.SystemSounds.Exclamation.Play();
        ConfigStore.Log((isTest ? "提醒测试" : "提醒触发") + "：" + rule.Text);
        _forceRedraw = true;
        _motionTimer.Start();
        RenderFrame();
    }

    private void EndActiveNotice()
    {
        if (_activeClockRule == null) return;
        _activeClockRule = null;
        Bounds = new Rectangle(_baseLocation, new Size(_noticeBaseWidth, _noticeBaseHeight));
        _noticeProgress = 0f;
    }

    private void TestFirstClockRule()
    {
        var rule = _cfg.ClockRules.FirstOrDefault();
        if (rule != null) TestClockRule(rule);
    }

    public void ApplyDisplayOptions()
    {
        RefreshTimeCalibration();
        RecalcSize();
        RenderFrame();
        ConfigStore.Log("时间显示选项/文字布局已更新");
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    private void CheckClockRules()
    {
        DateTime now = GetDisplayNow();
        if (_activeClockRule != null)
        {
            if (now >= _noticeUntil)
            {
                EndActiveNotice();
                _forceRedraw = true;
                RecalcSize();
                _motionTimer.Start();
            }
            return;
        }
        if (_cfg.DisabledForDate.Date == now.Date || _cfg.TemporaryDisabledUntil > now) return;
        foreach (var rule in _cfg.ClockRules)
        {
            if (rule.RepeatMode == ClockRepeatMode.Disabled ||
                (rule.RepeatMode == ClockRepeatMode.Once && rule.LastTriggeredDate != DateTime.MinValue) ||
                rule.LastTriggeredDate.Date == now.Date || now.Hour * 60 + now.Minute != rule.TimeMinutes) continue;
            bool dayMatches = rule.DayMode == ClockDayMode.EveryDay ||
                (rule.DayMode == ClockDayMode.Weekdays && now.DayOfWeek >= DayOfWeek.Monday && now.DayOfWeek <= DayOfWeek.Friday) ||
                (rule.DayMode == ClockDayMode.SpecificDate && rule.SpecificDate.Date == now.Date);
            if (!dayMatches) continue;
            rule.LastTriggeredDate = now.Date;
            _noticeTextColor = _cfg.TextColor;
            if (rule.PlaySound) System.Media.SystemSounds.Exclamation.Play();
            ConfigStore.Save(_cfg);
            if (rule.DisplaySeconds > 0)
            {
                StartClockRule(rule, isTest: false);
                break;
            }
            ConfigStore.Log("提醒已触发但显示时长为0：" + rule.Text);
        }
    }

    private void AnimateOverlays()
    {
        if (_activeClockRule != null)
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
        if (_activeClockRule == null && !_avoidCanvasActive && !_avoidCompact && !_cfg.MouseAvoidance) _motionTimer.Stop();
    }

    private void UpdateMouseAvoidance()
    {
        if (_activeClockRule != null || !Native.GetCursorPos(out var cursor)) return;
        var point = new Point(cursor.X, cursor.Y);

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
                _forceRedraw = true;
            }
            return;
        }

        if (_avoidCanvasActive && !_cfg.MouseAvoidance && !_avoidUnfolding)
        {
            BeginAvoidUnfold();
            return;
        }

        if (!_avoidCanvasActive && !_avoidCompact && _cfg.MouseAvoidance && Bounds.Contains(point))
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
            (bool Right, bool Up) first = rightHalf
                ? (upperHalf ? (false, false) : (true, false))
                : (upperHalf ? (false, true) : (true, true));
            (bool Right, bool Up) second = (Right: !first.Right, Up: !first.Up);
            var directions = new[]
            {
                (Right: first.Right, Up: first.Up),
                (Right: second.Right, Up: second.Up),
            };
            int Space((bool Right, bool Up) d) => Math.Min(d.Right ? roomRight : roomLeft, d.Up ? roomUp : roomDown);
            int desiredTileSize = Math.Max(28, JsonMini.Clamp(_cfg.MouseAvoidanceTileSize, 28, 140));
            var direction = Space(directions[0]) >= desiredTileSize || Space(directions[0]) >= Space(directions[1])
                ? directions[0] : directions[1];
            _avoidTileSize = Math.Max(1, Math.Min(desiredTileSize, Space(direction)));
            int tileScreenX = direction.Right ? _baseLocation.X + _avoidBaseWidth : _baseLocation.X - _avoidTileSize;
            int tileScreenY = direction.Up ? _baseLocation.Y - _avoidTileSize : _baseLocation.Y + _avoidBaseHeight;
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
    }

    private void RenderFrame()
    {
        if (!IsHandleCreated) return;
        string text = FormatText(GetDisplayNow());
        bool textChanged = text != _lastText;
        if (!textChanged && !_forceRedraw) return;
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
            g.FillRectangle(bgBrush, bounds.X + canvasOffsetX, bounds.Y,
                _activeClockRule != null ? _noticeBaseWidth : bounds.Width, _activeClockRule != null ? _noticeBaseHeight : bounds.Height);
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
            SizeF noticeSize = g.MeasureString(_activeClockRule.Text, _font);
            float nx = panelBounds.X + Math.Max(_pad, (panelBounds.Width - noticeSize.Width) / 2f);
            float ny = panelBounds.Y + Math.Max(_pad, (panelBounds.Height - noticeSize.Height) / 2f);
            if (_cfg.OutlineWidth > 0)
            {
                using var path = new GraphicsPath();
                path.AddString(_activeClockRule.Text, _font.FontFamily, (int)_font.Style, _font.Size,
                    new PointF(nx, ny), StringFormat.GenericTypographic);
                using var pen = new Pen(_cfg.OutlineColor, _cfg.OutlineWidth * 2f) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
            using var noticeBrush = new SolidBrush(_noticeTextColor);
            g.DrawString(_activeClockRule.Text, _font, noticeBrush, nx, ny, StringFormat.GenericTypographic);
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
        string dateNow = _cfg.ShowDate && (_cfg.DatePosition == DatePosition.Top || _cfg.DatePosition == DatePosition.Bottom)
            ? FormatDateOnly(now) : string.Empty;
        float contentH = dateNow.Length > 0
            ? _dateFont.GetHeight() + DateGap + _font.GetHeight()
            : _font.GetHeight();
        float y = bounds.Y + _pad + Math.Max(0f, (areaHeight - contentH) / 2f);
        TextAlignMode clockAlign = _cfg.ClockTextAlign;
        TextAlignMode dateAlign = _cfg.DateTextAlign;

        // 上下侧：时间与年月日分两行绘制，年月日字号更小、各自描边，避免与时间重叠
        if (_cfg.ShowDate && (_cfg.DatePosition == DatePosition.Top || _cfg.DatePosition == DatePosition.Bottom))
        {
            string date = FormatDateOnly(now);
            if (date.Length > 0)
            {
                string time = FormatTimeOnly(now);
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
        }

        DrawTextLine(g, FormatText(now), _font, x, areaWidth, clockAlign, y);
    }

    /// <summary>绘制单行文字：在 [x, x+areaWidth] 内按对齐方式定位，先描边再填充，保证完全同位。</summary>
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
        if (alpha > 0)
        {
            // Match the main panel's background alpha; UpdateLayeredWindow applies global window opacity to both.
            int fillAlpha = _cfg.BgAlpha > 0 ? _cfg.BgAlpha * 255 / 100 : 255;
            using var tileBrush = new SolidBrush(Color.FromArgb(alpha * fillAlpha / 255, Color.Black));
            g.FillRectangle(tileBrush, x, y, size, size);
        }
        if (alpha == 0) return;

        DateTime now = GetDisplayNow();
        // 块太小的时候不画时间，避免糊成一团
        if (size >= 44)
        {
            string compact = now.ToString(_cfg.Use24Hour ? "HH" : "h") + "\n" + now.ToString("mm");
            using var tileFont = new Font(_font.FontFamily, Math.Max(8f, size / 3.2f), FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.FromArgb(alpha, _cfg.TextColor));
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(compact, tileFont, textBrush, new RectangleF(x, y, size, size), format);
        }

        float junctionX = _avoidTileX < _avoidSourceX ? _avoidSourceX : _avoidSourceX + _avoidBaseWidth;
        float junctionY = _avoidTileY < _avoidSourceY ? _avoidSourceY : _avoidSourceY + _avoidBaseHeight;
        using var crossPen = new Pen(Color.FromArgb(Math.Min(alpha, 100), Color.White), 1f);
        g.DrawLine(crossPen, junctionX - 5, junctionY, junctionX + 5, junctionY);
        g.DrawLine(crossPen, junctionX, junctionY - 5, junctionX, junctionY + 5);
    }

    /// <summary>通过 UpdateLayeredWindow 推送预乘 alpha 位图（透明背景 + 整体透明度）。</summary>
    private void PushLayered(Bitmap bmp, int w, int h)
    {
        Premultiply(bmp);
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;
        try
        {
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            oldObj = Native.SelectObject(memDc, hBitmap);
            var dst = new Native.POINT(Left, Top);
            var size = new Native.SIZE(w, h);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION
            {
                BlendOp = Native.AC_SRC_OVER,
                SourceConstantAlpha = (byte)(_cfg.Opacity * 255 / 100),
                AlphaFormat = Native.AC_SRC_ALPHA,
            };
            bool ok = Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            if (!ok) DebugLog("UpdateLayeredWindow failed err=" + Marshal.GetLastWin32Error() +
                " size=" + w + "x" + h + " dst=(" + Left + "," + Top + ")");
        }
        finally
        {
            if (oldObj != IntPtr.Zero) Native.SelectObject(memDc, oldObj);
            if (hBitmap != IntPtr.Zero) Native.DeleteObject(hBitmap);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>GDI+ 位图是 straight alpha，UpdateLayeredWindow 需要 premultiplied alpha。</summary>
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

    // ---------------- 尺寸与位置 ----------------

    /// <summary>按文字测量结果自适应窗口尺寸；支持自定义宽高与整体缩放。</summary>
    public void RecalcSize()
    {
        string text = FormatText(GetDisplayNow());
        var sf = StringFormat.GenericTypographic;
        SizeF sz = _measureGfx.MeasureString(text, _font, PointF.Empty, sf);
        _pad = _cfg.OutlineWidth + 6;

        int w = (int)Math.Ceiling(sz.Width) + _pad * 2;
        int h = (int)Math.Ceiling(sz.Height) + _pad * 2;
        if (_cfg.ShowDate && (_cfg.DatePosition == DatePosition.Top || _cfg.DatePosition == DatePosition.Bottom))
        {
            string timeText = FormatTimeOnly(GetDisplayNow());
            string dateText = FormatDateOnly(GetDisplayNow());
            if (dateText.Length > 0)
            {
                SizeF timeSz = _measureGfx.MeasureString(timeText, _font, PointF.Empty, sf);
                SizeF dateSz = _measureGfx.MeasureString(dateText, _dateFont, PointF.Empty, sf);
                w = (int)Math.Ceiling(Math.Max(timeSz.Width, dateSz.Width)) + _pad * 2;
                // 两行独立排版：时间行高 + 间距 + 日期行高
                h = (int)Math.Ceiling(_font.GetHeight() + DateGap + _dateFont.GetHeight()) + _pad * 2;
            }
        }
        // 自定义宽高作为「下限」：文字变大时窗口自动跟着涨，避免文字溢出或挤偏
        if (_cfg.WindowWidth > 0) w = Math.Max(_cfg.WindowWidth, w);
        if (_cfg.WindowHeight > 0) h = Math.Max(_cfg.WindowHeight, h);
        w = Math.Max(w, 60);
        h = Math.Max(h, 24);

        if (w != Width || h != Height)
        {
            Size = new Size(w, h);
            if (IsHandleCreated && _cfg.Position != PositionPreset.None) ApplyPosition(false);
            _forceRedraw = true;
        }
    }

    private Rectangle WorkingArea()
    {
        var screens = Screen.AllScreens;
        int idx = _cfg.ScreenIndex;
        if (idx < 0 || idx >= screens.Length) { idx = 0; _cfg.ScreenIndex = 0; }
        return screens[idx].WorkingArea;
    }

    /// <summary>按四角预设或自定义坐标定位窗口，并防止越出可视区。</summary>
    public void ApplyPosition(bool save)
    {
        if (!IsHandleCreated) return;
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
                x = _cfg.WindowX >= 0 ? _cfg.WindowX : wa.Right - 320;
                y = _cfg.WindowY >= 0 ? _cfg.WindowY : wa.Top + 80;
                break;
        }
        if (_cfg.AllowOffscreenText)
        {
            x = JsonMini.Clamp(x, wa.Left - Width + 40, wa.Right - 40);
            y = JsonMini.Clamp(y, wa.Top - Height + 16, wa.Bottom - 16);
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

    // ---------------- 拖动与吸附（穿透关闭时） ----------------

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
            var waCompact = WorkingArea();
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

        var wa = WorkingArea();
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
            ConfigStore.Save(_cfg);
            ConfigStore.Log("时钟位置改变：(" + _cfg.WindowX + "," + _cfg.WindowY + ")");
        }
        else if (e.Button == MouseButtons.Right && !_cfg.MousePierce)
        {
            ShowContextMenu();
        }
    }

    // ---------------- 右键菜单（仅穿透关闭时呼出） ----------------

    // 复用同一个 ContextMenuStrip：不能在关闭事件里 Dispose，
    // 否则点击菜单项时 WinForms 内部仍会访问已释放对象而抛
    // ObjectDisposedException，导致"退出程序"等菜单项全部失效。
    private ContextMenuStrip? _menu;
    private ToolStripMenuItem? _pierceItem, _avoidItem;

    private void EnsureMenu()
    {
        if (_menu != null) return;
        _menu = new ContextMenuStrip();
        _menu.ShowImageMargin = false;
        _pierceItem = CheckItem("鼠标穿透", _cfg.MousePierce, () => ApplyPierce(!_cfg.MousePierce));
        _avoidItem = CheckItem("鼠标躲避", _cfg.MouseAvoidance, () => ApplyMouseAvoidance(!_cfg.MouseAvoidance));
        _menu.Items.Add(_pierceItem);
        _menu.Items.Add(_avoidItem);
        _menu.Items.Add("设置", null, (s, e) => ShowSettings());
        _menu.Items.Add("临时关闭十分钟", null, (s, e) => SetClockPause(TimeSpan.FromMinutes(10)));
        _menu.Items.Add("临时关闭一百二十分钟", null, (s, e) => SetClockPause(TimeSpan.FromMinutes(120)));
        _menu.Items.Add("当天关闭", null, (s, e) => { _cfg.DisabledForDate = DateTime.Today; ConfigStore.Save(_cfg); });
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出程序", null, (s, e) => CleanExit());
    }

    private void SetClockPause(TimeSpan duration)
    {
        _cfg.TemporaryDisabledUntil = DateTime.Now.Add(duration);
        ConfigStore.Save(_cfg);
    }

    private void ShowContextMenu()
    {
        EnsureMenu();
        // 每次显示前刷新勾选状态（配置可能被命令行/设置面板修改）
        if (_pierceItem != null) _pierceItem.Checked = _cfg.MousePierce;
        if (_avoidItem != null) _avoidItem.Checked = _cfg.MouseAvoidance;
        _menu!.Show(Cursor.Position);
        // 主窗口为「分层窗口 + 置顶」时，ContextMenuStrip 可能无法自动获得前台焦点，
        // 导致鼠标点击只关闭菜单而不触发菜单项。这里强制激活菜单窗口。
        try
        {
            if (_menu.IsHandleCreated) SetForegroundWindow(_menu.Handle);
        }
        catch { /* 激活失败不阻塞菜单显示 */ }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static ToolStripMenuItem CheckItem(string text, bool check, Action onClick)
    {
        var item = new ToolStripMenuItem(text) { Checked = check };
        item.Click += (s, e) => onClick();
        return item;
    }

    // ---------------- 设置应用（实时生效 + 持久化） ----------------

    private void RebuildFont()
    {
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
    }

    public void ApplyPierce(bool on)
    {
        _cfg.MousePierce = on;
        if (on) _cfg.MouseAvoidance = false;
        ConfigStore.Log("设置变更：鼠标穿透=" + on + "，鼠标躲避=" + _cfg.MouseAvoidance);
        UpdatePierceStyle();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplyMouseAvoidance(bool on)
    {
        _cfg.MouseAvoidance = on;
        if (on) _cfg.MousePierce = false;
        ConfigStore.Log("设置变更：鼠标躲避=" + on + "，鼠标穿透=" + _cfg.MousePierce);
        UpdatePierceStyle();
        if (on) _motionTimer.Start();
        else
        {
            if (_activeClockRule == null) _motionTimer.Start();
        }
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    private void UpdatePierceStyle()
    {
        if (!IsHandleCreated) return;
        int style = Native.GetWindowLongEx(Handle);
        style |= Native.WS_EX_LAYERED; // 保持分层样式不丢失
        if (_cfg.MousePierce) style |= Native.WS_EX_TRANSPARENT;
        else style &= ~Native.WS_EX_TRANSPARENT;
        Native.SetWindowLongEx(Handle, style);
        Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER |
            Native.SWP_FRAMECHANGED | Native.SWP_NOACTIVATE);
    }

    public void ApplyTopmost(bool on, bool save = true)
    {
        _cfg.Topmost = on;
        ConfigStore.Log("设置变更：始终置顶=" + on);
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
        RecalcSize();
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void Apply24Hour(bool on)
    {
        _cfg.Use24Hour = on;
        if (on) _cfg.ShowAmPm = false;
        ConfigStore.Log("设置变更：24小时制=" + on + "，显示AM/PM=" + _cfg.ShowAmPm);
        RecalcSize();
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
        ApplyPosition(true);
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
            if (_cfg.AutoStart && !enabled) AutoStart.SetEnabled(true);
            else if (!_cfg.AutoStart && enabled) AutoStart.SetEnabled(false);
        }
        catch { /* 自启校验失败不影响主功能 */ }
    }

    private void SyncSettings() => _settingsForm?.RefreshFromConfig();

    // ---------------- 设置面板 ----------------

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
