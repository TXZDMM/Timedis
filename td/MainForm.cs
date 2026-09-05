using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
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
    private static readonly uint CmdMsg = Native.RegisterWindowMessage("TimedisCommandMessage");

    private readonly AppConfig _cfg;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Bitmap _measureBitmap = new(1, 1);
    private readonly Graphics _measureGfx;

    private Font _font = null!;
    private int _pad = 8;
    private string _lastText = "";
    private bool _forceRedraw = true;
    private bool _exiting;
    private bool _dragging;
    private Point _dragOffset;
    private SettingsForm? _settingsForm;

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
        _timer.Tick += (s, e) => RenderFrame();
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
    }

    /// <summary>唯一合法退出入口：释放资源后正常退出。</summary>
    public void CleanExit()
    {
        DebugLog("CleanExit called, exiting=" + _exiting);
        if (_exiting) return;
        _exiting = true;
        try { _timer.Stop(); } catch { }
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
        try
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "timedis", "debug.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\n");
        }
        catch { }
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
        }
    }

    private static bool ResolveBool(int v, bool current)
        => v == 1 ? true : v == 0 ? false : !current;

    // ---------------- 时间渲染 ----------------

    private string FormatText(DateTime t)
    {
        return _cfg.Use24Hour
            ? (_cfg.ShowSeconds ? t.ToString("HH:mm:ss") : t.ToString("HH:mm"))
            : (_cfg.ShowSeconds ? t.ToString("h:mm:ss") : t.ToString("h:mm"));
    }

    private void RenderFrame()
    {
        if (!IsHandleCreated) return;
        string text = FormatText(DateTime.Now);
        bool textChanged = text != _lastText;
        if (!textChanged && !_forceRedraw) return;
        _lastText = text;
        _forceRedraw = false;

        int w = Math.Max(ClientSize.Width, 1);
        int h = Math.Max(ClientSize.Height, 1);

        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.Clear(Color.Transparent);

            Color bg = _cfg.BackgroundColor;
            if (bg.A > 0)
            {
                using var bgBrush = new SolidBrush(bg);
                g.FillRectangle(bgBrush, 0, 0, w, h);
            }

            if (_cfg.OutlineWidth > 0)
            {
                using var path = new GraphicsPath();
                path.AddString(text, _font.FontFamily, (int)_font.Style, _font.Size,
                    new PointF(_pad, _pad), StringFormat.GenericTypographic);
                using var pen = new Pen(_cfg.OutlineColor, _cfg.OutlineWidth * 2f)
                {
                    LineJoin = LineJoin.Round,
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                };
                g.DrawPath(pen, path);
            }

            using var brush = new SolidBrush(_cfg.TextColor);
            g.DrawString(text, _font, brush, _pad, _pad, StringFormat.GenericTypographic);
        }

        PushLayered(bmp, w, h);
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
        string text = FormatText(DateTime.Now);
        var sf = StringFormat.GenericTypographic;
        SizeF sz = _measureGfx.MeasureString(text, _font, PointF.Empty, sf);
        _pad = _cfg.OutlineWidth + 6;

        int w = (int)Math.Ceiling(sz.Width) + _pad * 2;
        int h = (int)Math.Ceiling(sz.Height) + _pad * 2;
        if (_cfg.WindowWidth > 0) w = _cfg.WindowWidth;
        if (_cfg.WindowHeight > 0) h = _cfg.WindowHeight;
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
        var wa = WorkingArea();
        int x, y;
        switch (_cfg.Position)
        {
            case PositionPreset.TopLeft: x = wa.X + CornerMargin; y = wa.Y + CornerMargin; break;
            case PositionPreset.TopRight: x = wa.Right - Width - CornerMargin; y = wa.Y + CornerMargin; break;
            case PositionPreset.BottomLeft: x = wa.X + CornerMargin; y = wa.Bottom - Height - CornerMargin; break;
            case PositionPreset.BottomRight: x = wa.Right - Width - CornerMargin; y = wa.Bottom - Height - CornerMargin; break;
            default:
                x = _cfg.WindowX >= 0 ? _cfg.WindowX : wa.Right - Width - CornerMargin;
                y = _cfg.WindowY >= 0 ? _cfg.WindowY : wa.Top + CornerMargin;
                break;
        }
        x = JsonMini.Clamp(x, wa.Left, Math.Max(wa.Left, wa.Right - Width - 4));
        y = JsonMini.Clamp(y, wa.Top, Math.Max(wa.Top, wa.Bottom - Height - 4));

        Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0,
            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        _cfg.WindowX = x;
        _cfg.WindowY = y;
        if (save) ConfigStore.Save(_cfg);
    }

    // ---------------- 拖动与吸附（穿透关闭时） ----------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && !_cfg.MousePierce)
        {
            _dragging = true;
            _dragOffset = e.Location;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        Point p = PointToScreen(e.Location);
        int x = p.X - _dragOffset.X;
        int y = p.Y - _dragOffset.Y;

        var wa = WorkingArea();
        if (Math.Abs(x - wa.Left) < SnapDistance) x = wa.Left;
        if (Math.Abs(y - wa.Top) < SnapDistance) y = wa.Top;
        if (Math.Abs(wa.Right - (x + Width)) < SnapDistance) x = wa.Right - Width;
        if (Math.Abs(wa.Bottom - (y + Height)) < SnapDistance) y = wa.Bottom - Height;

        Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0,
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
            _cfg.WindowX = Left;
            _cfg.WindowY = Top;
            ConfigStore.Save(_cfg);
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
    private ToolStripMenuItem? _secItem, _pierceItem, _topItem, _autoItem;

    private void EnsureMenu()
    {
        if (_menu != null) return;
        _menu = new ContextMenuStrip();
        _menu.ShowImageMargin = false;
        _menu.Items.Add("设置(&S)...", null, (s, e) => ShowSettings());
        _menu.Items.Add(new ToolStripSeparator());
        _secItem = CheckItem("显示秒数(&K)", _cfg.ShowSeconds, () => ApplySeconds(!_cfg.ShowSeconds));
        _pierceItem = CheckItem("鼠标穿透(&P)", _cfg.MousePierce, () => ApplyPierce(!_cfg.MousePierce));
        _topItem = CheckItem("始终置顶(&T)", _cfg.Topmost, () => ApplyTopmost(!_cfg.Topmost));
        _autoItem = CheckItem("开机自启(&A)", _cfg.AutoStart, () => ApplyAutoStart(!_cfg.AutoStart));
        _menu.Items.Add(_secItem);
        _menu.Items.Add(_pierceItem);
        _menu.Items.Add(_topItem);
        _menu.Items.Add(_autoItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出程序(&X)", null, (s, e) => CleanExit());
    }

    private void ShowContextMenu()
    {
        EnsureMenu();
        // 每次显示前刷新勾选状态（配置可能被命令行/设置面板修改）
        if (_secItem != null) _secItem.Checked = _cfg.ShowSeconds;
        if (_pierceItem != null) _pierceItem.Checked = _cfg.MousePierce;
        if (_topItem != null) _topItem.Checked = _cfg.Topmost;
        if (_autoItem != null) _autoItem.Checked = _cfg.AutoStart;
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
    }

    public void ApplyPierce(bool on)
    {
        _cfg.MousePierce = on;
        UpdatePierceStyle();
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
        RecalcSize();
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void Apply24Hour(bool on)
    {
        _cfg.Use24Hour = on;
        RecalcSize();
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplyOpacity(int value)
    {
        _cfg.Opacity = JsonMini.Clamp(value, 10, 100);
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplyFontSize(int px)
    {
        _cfg.FontSize = JsonMini.Clamp(px, 12, 288);
        RebuildFont();
        RecalcSize();
        RenderFrame();
        ConfigStore.Save(_cfg);
        SyncSettings();
    }

    public void ApplyAppearance()
    {
        RebuildFont();
        RecalcSize();
        _forceRedraw = true;
        RenderFrame();
        ConfigStore.Save(_cfg);
    }

    public void ApplyPreset(PositionPreset preset)
    {
        _cfg.Position = preset;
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
        if (_settingsForm == null || _settingsForm.IsDisposed)
        {
            _settingsForm = new SettingsForm(this);
            _settingsForm.FormClosed += (s, e) => _settingsForm = null;
        }
        if (!_settingsForm.Visible) _settingsForm.Show(this);
        _settingsForm.Activate();
        _settingsForm.TopMost = _cfg.Topmost;
    }
}
