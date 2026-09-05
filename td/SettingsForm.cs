using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Timedis;

/// <summary>
/// 独立弹窗设置面板：外观 / 位置 / 功能三类配置。
/// 所有设置修改实时生效并立即写入配置文件；底部「确定」按钮关闭面板，另提供「恢复默认」。
/// </summary>
public class SettingsForm : Form
{
    private const int RowH = 46;   // 行距 ≥ TrackBar 实际最小高度(45)，保证滑块不遮挡相邻行
    private readonly MainForm _main;
    private readonly AppConfig _cfg;
    private bool _loading;
    private readonly System.Windows.Forms.Timer _posTimer;

    // 外观
    private ComboBox _fontCombo = null!;
    private NumericUpDown _sizeNum = null!;
    private ComboBox _styleCombo = null!;
    private Button _textColorBtn = null!;
    private NumericUpDown _outlineNum = null!;
    private Button _outlineColorBtn = null!;
    private Button _bgColorBtn = null!;
    private TrackBar _bgAlphaBar = null!;
    private Label _bgAlphaLbl = null!;
    private TrackBar _opacityBar = null!;
    private Label _opacityLbl = null!;
    private TrackBar _scaleBar = null!;
    private Label _scaleLbl = null!;
    private NumericUpDown _widthNum = null!;
    private NumericUpDown _heightNum = null!;

    // 位置
    private ComboBox _screenCombo = null!;
    private NumericUpDown _xNum = null!;
    private NumericUpDown _yNum = null!;

    // 功能
    private CheckBox _topCk = null!;
    private CheckBox _secCk = null!;
    private CheckBox _pierceCk = null!;
    private CheckBox _autostartCk = null!;
    private ComboBox _hourCombo = null!;

    public SettingsForm(MainForm main)
    {
        _main = main;
        _cfg = main.Config;
        Text = "Timedis 设置";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScroll = true;
        ClientSize = new Size(500, 880);   // 高度容纳全部内容（RowH=46 时内容约 862px），底部按钮直接可见无需滚动
        Font = new Font("Microsoft YaHei UI", 9f);

        BuildUi();
        RefreshFromConfig();

        _posTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _posTimer.Tick += (s, e) => SyncPosDisplay();
        _posTimer.Start();
        FormClosed += (s, e) => _posTimer.Stop();
    }

    // ---------------- UI 构建 ----------------

    private void BuildUi()
    {
        const int gw = 470; // 组框宽度
        int gy = 8;

        gy = BuildAppearance(gy, gw);
        gy = BuildPosition(gy, gw);
        gy = BuildFunctions(gy, gw);

        // 底部按钮：关于 + 恢复默认 + 确定
        var aboutBtn = new Button { Text = "关于", Location = new Point(200, gy), Width = 86, Height = 30 };
        aboutBtn.Click += (s, e) => ShowAbout();
        Controls.Add(aboutBtn);

        var resetBtn = new Button { Text = "恢复默认", Location = new Point(294, gy), Width = 86, Height = 30 };
        resetBtn.Click += (s, e) => ResetToDefaults();
        Controls.Add(resetBtn);

        var okBtn = new Button { Text = "确定", Location = new Point(388, gy), Width = 86, Height = 30 };
        okBtn.Click += (s, e) => Close();
        Controls.Add(okBtn);

        AutoScrollMinSize = new Size(0, gy + 44);
    }

    private void ShowAbout()
    {
        using var about = new AboutForm();
        about.ShowDialog(this);
    }

    private int BuildAppearance(int gy, int gw)
    {
        var g = MakeGroup("外观", 10, gy, gw);
        int x = 16;
        int y = 28;

        AddLabel(g, "字体：", x, y + 4);
        _fontCombo = AddCombo(g, x + 58, y, gw - 90);
        PopulateFonts();
        _fontCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.FontName = _fontCombo.Text; _main.ApplyAppearance(); } };
        y += RowH;

        AddLabel(g, "字号：", x, y + 4);
        _sizeNum = AddNum(g, x + 58, y, 90, 12, 288, 2);
        _sizeNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.FontSize = (float)_sizeNum.Value; _main.ApplyAppearance(); } };
        AddLabel(g, "像素（基准）", x + 156, y + 4);
        AddLabel(g, "字重：", x + 248, y + 4);
        _styleCombo = AddCombo(g, x + 296, y, 90);
        _styleCombo.Items.AddRange(new object[] { "常规", "粗体" });
        _styleCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.FontBold = _styleCombo.SelectedIndex == 1; _main.ApplyAppearance(); } };
        y += RowH;

        AddLabel(g, "文字颜色：", x, y + 4);
        _textColorBtn = AddColorBtn(g, x + 76, y, 56);
        _textColorBtn.Click += (s, e) => PickColor(c => { _cfg.TextColorArgb = c.ToArgb(); _main.ApplyAppearance(); }, _cfg.TextColor);
        AddLabel(g, "描边宽度：", x + 144, y + 4);
        _outlineNum = AddNum(g, x + 218, y, 50, 0, 12, 1);
        _outlineNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.OutlineWidth = (int)_outlineNum.Value; _main.ApplyAppearance(); } };
        AddLabel(g, "描边色：", x + 278, y + 4);
        _outlineColorBtn = AddColorBtn(g, x + 336, y, 40);
        _outlineColorBtn.Click += (s, e) => PickColor(c => { _cfg.OutlineColorArgb = c.ToArgb(); _main.ApplyAppearance(); }, _cfg.OutlineColor);
        y += RowH;

        AddLabel(g, "背景填充：", x, y + 4);
        _bgColorBtn = AddColorBtn(g, x + 76, y, 56);
        _bgColorBtn.Click += (s, e) => PickColor(
            c => { _cfg.BgColorArgb = (c.ToArgb() & 0xFFFFFF) | unchecked((int)0xFF000000); _main.ApplyAppearance(); },
            Color.FromArgb((_cfg.BgColorArgb & 0xFFFFFF) | unchecked((int)0xFF000000)));
        AddLabel(g, "背景不透明度：", x + 144, y + 4);
        _bgAlphaBar = AddTrack(g, x + 258, y, 140, 0, 100);
        _bgAlphaBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.BgAlpha = _bgAlphaBar.Value; _bgAlphaLbl.Text = _bgAlphaBar.Value + "%"; _main.ApplyAppearance(); } };
        _bgAlphaLbl = AddLabel(g, "0%", x + 406, y + 4);
        y += RowH;

        AddLabel(g, "窗口透明度：", x, y + 4);
        _opacityBar = AddTrack(g, x + 92, y, 220, 10, 100);
        _opacityBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.Opacity = _opacityBar.Value; _opacityLbl.Text = _opacityBar.Value + "%"; _main.ApplyOpacity(_opacityBar.Value); } };
        _opacityLbl = AddLabel(g, "100%", x + 320, y + 4);
        y += RowH;

        AddLabel(g, "窗口缩放(文字等比)：", x, y + 4);
        _scaleBar = AddTrack(g, x + 146, y, 220, 50, 300);
        _scaleBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowScalePercent = _scaleBar.Value; _scaleLbl.Text = _scaleBar.Value + "%"; _main.ApplyAppearance(); } };
        _scaleLbl = AddLabel(g, "100%", x + 374, y + 4);
        y += RowH;

        AddLabel(g, "窗口宽(0=自适应)：", x, y + 4);
        _widthNum = AddNum(g, x + 132, y, 70, 0, 4000, 10);
        _widthNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowWidth = (int)_widthNum.Value; _main.ApplyAppearance(); } };
        AddLabel(g, "高：", x + 210, y + 4);
        _heightNum = AddNum(g, x + 236, y, 70, 0, 4000, 10);
        _heightNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowHeight = (int)_heightNum.Value; _main.ApplyAppearance(); } };
        var resetBtn = new Button { Text = "重置自适应", Location = new Point(x + 318, y - 2), Width = 84, Height = 26 };
        resetBtn.Click += (s, e) =>
        {
            _loading = true;
            _widthNum.Value = 0;
            _heightNum.Value = 0;
            _loading = false;
            _cfg.WindowWidth = 0;
            _cfg.WindowHeight = 0;
            _main.ApplyAppearance();
        };
        g.Controls.Add(resetBtn);

        g.Height = y + RowH + 2;
        return gy + g.Height + 10;
    }

    private int BuildPosition(int gy, int gw)
    {
        var g = MakeGroup("位置", 10, gy, gw);
        int x = 16;
        int y = 28;

        AddLabel(g, "屏幕：", x, y + 4);
        _screenCombo = AddCombo(g, x + 56, y, 150);
        var screens = Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
            _screenCombo.Items.Add($"屏幕 {i + 1}  ({screens[i].Bounds.Width}×{screens[i].Bounds.Height})");
        _screenCombo.SelectedIndexChanged += (s, e) => { if (!_loading) _main.ApplyScreen(_screenCombo.SelectedIndex); };

        var tl = AddCornerBtn(g, "左上", x + 220, y);
        tl.Click += (s, e) => _main.ApplyPreset(PositionPreset.TopLeft);
        var tr = AddCornerBtn(g, "右上", x + 270, y);
        tr.Click += (s, e) => _main.ApplyPreset(PositionPreset.TopRight);
        var bl = AddCornerBtn(g, "左下", x + 320, y);
        bl.Click += (s, e) => _main.ApplyPreset(PositionPreset.BottomLeft);
        var br = AddCornerBtn(g, "右下", x + 370, y);
        br.Click += (s, e) => _main.ApplyPreset(PositionPreset.BottomRight);
        y += RowH;

        AddLabel(g, "坐标 X：", x, y + 4);
        _xNum = AddNum(g, x + 60, y, 90, -8000, 8000, 1);
        AddLabel(g, "Y：", x + 158, y + 4);
        _yNum = AddNum(g, x + 184, y, 90, -8000, 8000, 1);
        var applyBtn = new Button { Text = "应用坐标", Location = new Point(x + 286, y - 2), Width = 80, Height = 26 };
        applyBtn.Click += (s, e) => { if (!_loading) _main.ApplyCustomPosition((int)_xNum.Value, (int)_yNum.Value); };
        g.Controls.Add(applyBtn);
        AddLabel(g, "（拖动时钟窗口后自动保存）", x + 374, y + 4);

        g.Height = y + RowH + 2;
        return gy + g.Height + 10;
    }

    private int BuildFunctions(int gy, int gw)
    {
        var g = MakeGroup("功能", 10, gy, gw);
        int x = 16;
        int y = 28;

        _topCk = AddCheck(g, "始终置顶", x, y);
        _topCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyTopmost(_topCk.Checked); };
        _secCk = AddCheck(g, "显示秒数", x + 150, y);
        _secCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplySeconds(_secCk.Checked); };
        y += RowH;

        _pierceCk = AddCheck(g, "鼠标穿透（左右键均穿透）", x, y);
        _pierceCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyPierce(_pierceCk.Checked); };
        _autostartCk = AddCheck(g, "开机自启", x + 258, y);
        _autostartCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyAutoStart(_autostartCk.Checked); };
        y += RowH;

        AddLabel(g, "时间制式：", x, y + 4);
        _hourCombo = AddCombo(g, x + 80, y, 140);
        _hourCombo.Items.AddRange(new object[] { "24 小时制", "12 小时制" });
        _hourCombo.SelectedIndexChanged += (s, e) => { if (!_loading) _main.Apply24Hour(_hourCombo.SelectedIndex == 0); };

        g.Height = y + RowH + 2;
        return gy + g.Height + 10;
    }

    // ---------------- 控件工厂 ----------------

    private GroupBox MakeGroup(string title, int x, int y, int width)
    {
        var g = new GroupBox { Text = title, Location = new Point(x, y), Width = width, Height = 100 };
        Controls.Add(g);
        return g;
    }

    private static Label AddLabel(Control parent, string text, int x, int y)
    {
        var l = new Label { Text = text, AutoSize = true, Location = new Point(x, y) };
        parent.Controls.Add(l);
        return l;
    }

    private static ComboBox AddCombo(Control parent, int x, int y, int width)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(x, y), Width = width };
        parent.Controls.Add(c);
        return c;
    }

    private static NumericUpDown AddNum(Control parent, int x, int y, int width, int min, int max, int inc)
    {
        var n = new NumericUpDown
        {
            Location = new Point(x, y),
            Width = width,
            Minimum = min,
            Maximum = max,
            Increment = inc,
            ThousandsSeparator = false,
        };
        parent.Controls.Add(n);
        return n;
    }

    private static Button AddColorBtn(Control parent, int x, int y, int width)
    {
        var b = new Button { Location = new Point(x, y), Width = width, Height = 26, FlatStyle = FlatStyle.Flat };
        b.FlatAppearance.BorderColor = Color.Gray;
        parent.Controls.Add(b);
        return b;
    }

    private static TrackBar AddTrack(Control parent, int x, int y, int width, int min, int max)
    {
        var t = new TrackBar
        {
            Location = new Point(x, y - 2),
            Width = width,
            Height = 45,      // TrackBar 最小高度 45（MinimumSize），显式声明避免歧义
            Minimum = min,
            Maximum = max,
            TickStyle = TickStyle.None,
            SmallChange = 1,
            LargeChange = 5,
        };
        parent.Controls.Add(t);
        return t;
    }

    private static CheckBox AddCheck(Control parent, string text, int x, int y)
    {
        var c = new CheckBox { Text = text, Location = new Point(x, y), AutoSize = true };
        parent.Controls.Add(c);
        return c;
    }

    private static Button AddCornerBtn(Control parent, string text, int x, int y)
    {
        var b = new Button { Text = text, Location = new Point(x, y), Width = 44, Height = 26 };
        parent.Controls.Add(b);
        return b;
    }

    private void PopulateFonts()
    {
        var families = FontFamily.Families
            .Where(f => f.IsStyleAvailable(FontStyle.Regular) && !IsSymbolFont(f.Name))
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => f.Name)
            .ToList();
        _fontCombo.Items.AddRange(families.Cast<object>().ToArray());
    }

    private static bool IsSymbolFont(string name)
    {
        string n = name.ToLowerInvariant();
        return n.Contains("symbol") || n.Contains("wingdings") || n.Contains("webdings")
            || n.Contains("marlett") || n.Contains("segoe ui symbol") || n.Contains("emoji")
            || n.Contains("outlook") || n.Contains("hololens");
    }

    private void PickColor(Action<Color> onPick, Color initial)
    {
        using var dlg = new ColorDialog { Color = initial, FullOpen = true };
        if (dlg.ShowDialog(this) == DialogResult.OK) onPick(dlg.Color);
    }

    /// <summary>把全部配置恢复为出厂默认，并实时应用。</summary>
    private void ResetToDefaults()
    {
        var def = new AppConfig();
        _cfg.ShowSeconds = def.ShowSeconds;
        _cfg.Use24Hour = def.Use24Hour;
        _cfg.FontName = def.FontName;
        _cfg.FontSize = def.FontSize;
        _cfg.FontBold = def.FontBold;
        _cfg.TextColorArgb = def.TextColorArgb;
        _cfg.OutlineColorArgb = def.OutlineColorArgb;
        _cfg.OutlineWidth = def.OutlineWidth;
        _cfg.BgColorArgb = def.BgColorArgb;
        _cfg.BgAlpha = def.BgAlpha;
        _cfg.Opacity = def.Opacity;
        _cfg.WindowScalePercent = def.WindowScalePercent;
        _cfg.WindowWidth = def.WindowWidth;
        _cfg.WindowHeight = def.WindowHeight;
        _cfg.Position = def.Position;
        _cfg.Topmost = def.Topmost;
        _cfg.MousePierce = def.MousePierce;
        _cfg.ScreenIndex = def.ScreenIndex;
        _main.ApplyAppearance();
        _main.ApplyPosition(true);
        _main.ApplyPierce(_cfg.MousePierce);
        _main.ApplyTopmost(_cfg.Topmost);
        RefreshFromConfig();
    }

    // ---------------- 配置同步 ----------------

    /// <summary>从配置刷新控件显示（命令行/外部修改时同步），_loading 防回环。</summary>
    public void RefreshFromConfig()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            SelectCombo(_fontCombo, _cfg.FontName);
            _sizeNum.Value = JsonMini.Clamp((decimal)_cfg.FontSize, _sizeNum.Minimum, _sizeNum.Maximum);
            _styleCombo.SelectedIndex = _cfg.FontBold ? 1 : 0;
            _textColorBtn.BackColor = _cfg.TextColor;
            _outlineNum.Value = JsonMini.Clamp(_cfg.OutlineWidth, 0, 12);
            _outlineColorBtn.BackColor = _cfg.OutlineColor;
            _bgColorBtn.BackColor = Color.FromArgb((_cfg.BgColorArgb & 0xFFFFFF) | unchecked((int)0xFF000000));
            _bgAlphaBar.Value = JsonMini.Clamp(_cfg.BgAlpha, 0, 100);
            _bgAlphaLbl.Text = _cfg.BgAlpha + "%";
            _opacityBar.Value = JsonMini.Clamp(_cfg.Opacity, 10, 100);
            _opacityLbl.Text = _cfg.Opacity + "%";
            _scaleBar.Value = JsonMini.Clamp(_cfg.WindowScalePercent, 50, 300);
            _scaleLbl.Text = _cfg.WindowScalePercent + "%";
            _widthNum.Value = JsonMini.Clamp(_cfg.WindowWidth, 0, 4000);
            _heightNum.Value = JsonMini.Clamp(_cfg.WindowHeight, 0, 4000);
            if (_screenCombo.Items.Count > 0)
                _screenCombo.SelectedIndex = JsonMini.Clamp(_cfg.ScreenIndex, 0, _screenCombo.Items.Count - 1);
            _topCk.Checked = _cfg.Topmost;
            _secCk.Checked = _cfg.ShowSeconds;
            _pierceCk.Checked = _cfg.MousePierce;
            _autostartCk.Checked = _cfg.AutoStart;
            _hourCombo.SelectedIndex = _cfg.Use24Hour ? 0 : 1;
        }
        finally
        {
            _loading = false;
        }
        SyncPosDisplay();
    }

    private void SyncPosDisplay()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            if (_main.IsHandleCreated)
            {
                _xNum.Value = JsonMini.Clamp(_main.Left, _xNum.Minimum, _xNum.Maximum);
                _yNum.Value = JsonMini.Clamp(_main.Top, _yNum.Minimum, _yNum.Maximum);
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private static void SelectCombo(ComboBox combo, string value)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (string.Equals(combo.Items[i]?.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }
}

