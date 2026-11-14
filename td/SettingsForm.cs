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
    private bool _gridUpdating;     // 列表整表刷新时的回环保护（避免勾选事件被误触发）
    private long _logLength = -1;   // 日志页已加载的文件长度，未变化则不重读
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
    private Control _contentParent = null!;
    private DataGridView _clockGrid = null!;
    private ComboBox _noticeDirection = null!;
    private CheckBox _noticeMovesCk = null!;
    private NumericUpDown _xNum = null!;
    private NumericUpDown _yNum = null!;
    private ComboBox _clockAlignCombo = null!;
    private ComboBox _dateAlignCombo = null!;

    // 功能
    private CheckBox _topCk = null!;
    private CheckBox _secCk = null!;
    private CheckBox _pierceCk = null!;
    private CheckBox _avoidCk = null!;
    private CheckBox _autostartCk = null!;
    private ComboBox _hourCombo = null!;
    private CheckBox _ampmCk = null!;
    private CheckBox _dateCk = null!;
    private CheckBox _yearCk = null!;
    private CheckBox _monthCk = null!;
    private CheckBox _dayCk = null!;
    private Panel _dateOptionsPanel = null!;
    private CheckBox _offscreenCk = null!;
    private CheckBox _multipleCk = null!;
    private NumericUpDown _avoidDelayNum = null!;
    private NumericUpDown _avoidSizeNum = null!;
    private ComboBox _calibrationCombo = null!;
    private TextBox _serverText = null!;
    private TextBox _logText = null!;
    private System.Windows.Forms.Timer _logTimer = null!;

    public SettingsForm(MainForm main)
    {
        _main = main;
        _cfg = main.Config;
        Text = "Timedis 设置";
        // 窗口可调整大小，但设置最小尺寸，避免列表被压缩到看不全
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        MinimumSize = new Size(1096, 408);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScroll = false;
        ClientSize = new Size(1080, 360);
        TopMost = true;
        Font = new Font("Microsoft YaHei UI", 9f);

        BuildUi();
        RefreshFromConfig();

        _posTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _posTimer.Tick += (s, e) => SyncPosDisplay();
        _posTimer.Start();
        FormClosed += (s, e) => _posTimer.Stop();
        Shown += (s, e) => { BringToFront(); Activate(); };
    }

    // ---------------- UI 构建 ----------------

    private void BuildUi()
    {
        const int gw = 1020; // 组框宽度
        var tabs = new TabControl { Location = new Point(8, 8), Size = new Size(1064, 280), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        var appearancePage = new TabPage("外观");
        var positionPage = new TabPage("位置");
        var functionPage = new TabPage("功能");
        var clockPage = new TabPage("时钟");
        var aboutPage = new TabPage("关于");
        var logPage = new TabPage("日志");
        tabs.TabPages.AddRange(new[] { appearancePage, positionPage, functionPage, clockPage, aboutPage, logPage });
        Controls.Add(tabs);
        _contentParent = appearancePage;
        BuildAppearance(8, gw);
        _contentParent = positionPage;
        BuildPosition(8, gw);
        _contentParent = functionPage;
        BuildFunctions(8, gw);
        BuildClockTab(clockPage);
        BuildAboutTab(aboutPage);
        BuildLogTab(logPage);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(8, 7, 12, 7) };
        var okBtn = new Button { Text = "确定", Width = 86, Dock = DockStyle.Right };
        okBtn.Click += (s, e) => Close();
        var resetBtn = new Button { Text = "恢复默认", Width = 92, Dock = DockStyle.Right };
        resetBtn.Click += (s, e) => ResetToDefaults();
        var exitBtn = new Button { Text = "退出程序", Width = 92, Dock = DockStyle.Left };
        exitBtn.Click += (s, e) => _main.CleanExit();
        footer.Controls.Add(okBtn);
        footer.Controls.Add(resetBtn);
        footer.Controls.Add(exitBtn);
        Controls.Add(footer);
        footer.BringToFront();
        _logTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _logTimer.Tick += (s, e) => RefreshLog();
        _logTimer.Start();
        FormClosed += (s, e) => _logTimer.Stop();
    }

    private void BuildLogTab(TabPage page)
    {
        _logText = new TextBox
        {
            Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill, Font = new Font("Consolas", 9f), BackColor = Color.White,
        };
        var refresh = new Button { Text = "刷新", Dock = DockStyle.Bottom, Height = 32 };
        refresh.Click += (s, e) => RefreshLog();
        page.Controls.Add(_logText);
        page.Controls.Add(refresh);
        RefreshLog();
    }

    private void RefreshLog()
    {
        if (_logText == null || IsDisposed) return;
        try
        {
            if (!System.IO.File.Exists(ConfigStore.LogPath))
            {
                if (_logLength != -2) { _logText.Text = "暂无日志。"; _logLength = -2; }
                return;
            }
            long length = new System.IO.FileInfo(ConfigStore.LogPath).Length;
            if (length == _logLength) return;   // 文件没变化就不重读，避免 2 秒一次反复整文件加载
            _logLength = length;
            _logText.Text = System.IO.File.ReadAllText(ConfigStore.LogPath);
            _logText.SelectionStart = _logText.TextLength;
            _logText.ScrollToCaret();
        }
        catch (Exception ex) { _logText.Text = "读取日志失败：" + ex.Message; }
    }

    private void BuildClockTab(TabPage page)
    {
        page.Padding = new Padding(6, 4, 6, 4);

        // 用 TableLayoutPanel 分区：方向 / 列表 / 按钮，列表自适应窗口大小，任何列都不会越界
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(2) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));

        var direction = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2) };
        direction.Controls.Add(new Label { Text = "提醒方向：", AutoSize = true, Location = new Point(6, 8) });
        _noticeDirection = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(82, 4), Width = 150 };
        _noticeDirection.Items.AddRange(new object[] { "左侧顺滑拉出", "右侧顺滑拉出" });
        _noticeDirection.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.ClockNoticeFromLeft = _noticeDirection.SelectedIndex == 0; ConfigStore.Save(_cfg); _main.ApplyDisplayOptions(); } };
        direction.Controls.Add(_noticeDirection);
        _noticeMovesCk = new CheckBox { Text = "时钟随面板一起移动", AutoSize = true, Location = new Point(244, 7) };
        _noticeMovesCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.NoticeMovesClock = _noticeMovesCk.Checked;
            ConfigStore.Log("设置变更：提醒时时钟随面板移动=" + _cfg.NoticeMovesClock);
            ConfigStore.Save(_cfg);
        };
        direction.Controls.Add(_noticeMovesCk);
        layout.Controls.Add(direction, 0, 0);

        _clockGrid = new DataGridView
        {
            Dock = DockStyle.Fill, Margin = new Padding(4, 2, 4, 2),
            ReadOnly = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            AllowUserToResizeRows = false,
            BackgroundColor = Color.White, BorderStyle = BorderStyle.FixedSingle, RowTemplate = { Height = 28 },
        };

        string[] names = { "Day", "Time", "Text", "Seconds" };
        string[] headers = { "天", "时间", "文本", "显示秒数" };
        int[] weights = { 80, 70, 220, 72 };
        for (int i = 0; i < names.Length; i++)
        {
            _clockGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = names[i], HeaderText = headers[i], FillWeight = weights[i], ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            });
        }

        // 启用 / 声音 改为列表内勾选（替代原先的「启用所选」按钮与文字列）
        _clockGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Enabled", HeaderText = "启用", Width = 58,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            FalseValue = false, TrueValue = true,
        });
        _clockGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Sound", HeaderText = "声音", Width = 58,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            FalseValue = false, TrueValue = true,
        });

        _clockGrid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && !IsCheckColumn(e.ColumnIndex)) EditClockRule(e.RowIndex); };
        _clockGrid.CurrentCellDirtyStateChanged += (s, e) =>
        {
            if (_gridUpdating) return;
            if (_clockGrid.IsCurrentCellDirty) _clockGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _clockGrid.CellValueChanged += (s, e) => ClockGridCellChanged(e);
        layout.Controls.Add(_clockGrid, 0, 1);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false, Padding = new Padding(2, 8, 0, 0), Margin = new Padding(0),
        };
        var add = new Button { Text = "新增", Width = 82 };
        add.Click += (s, e) => EditClockRule(-1);
        var edit = new Button { Text = "修改", Width = 82 };
        edit.Click += (s, e) => { if (_clockGrid.CurrentRow != null) EditClockRule(_clockGrid.CurrentRow.Index); };
        var delete = new Button { Text = "删除", Width = 82 };
        delete.Click += (s, e) => { if (_clockGrid.CurrentRow != null) { _cfg.ClockRules.RemoveAt(_clockGrid.CurrentRow.Index); SaveClockRules(); } };
        var test = new Button { Text = "测试", Width = 72 };
        test.Click += (s, e) => { if (_clockGrid.CurrentRow != null) _main.TestClockRule(_cfg.ClockRules[_clockGrid.CurrentRow.Index]); };
        buttons.Controls.Add(add); buttons.Controls.Add(edit); buttons.Controls.Add(delete); buttons.Controls.Add(test);
        layout.Controls.Add(buttons, 0, 2);

        page.Controls.Add(layout);
    }

    private bool IsCheckColumn(int columnIndex)
        => columnIndex >= 0 && columnIndex < _clockGrid.Columns.Count &&
           _clockGrid.Columns[columnIndex] is DataGridViewCheckBoxColumn;

    /// <summary>列表内勾选「启用 / 声音」时直接改写对应提醒条目并保存。</summary>
    private void ClockGridCellChanged(DataGridViewCellEventArgs e)
    {
        if (_gridUpdating || e.RowIndex < 0 || e.RowIndex >= _cfg.ClockRules.Count) return;
        if (!IsCheckColumn(e.ColumnIndex)) return;
        string column = _clockGrid.Columns[e.ColumnIndex].Name;
        object? value = _clockGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value;
        bool on = value is bool b && b;
        var rule = _cfg.ClockRules[e.RowIndex];
        if (column == "Enabled")
        {
            if (on) { rule.RepeatMode = ClockRepeatMode.Repeat; rule.LastTriggeredDate = DateTime.MinValue; }
            else rule.RepeatMode = ClockRepeatMode.Disabled;
            ConfigStore.Log("设置变更：提醒启用=" + on + "（" + rule.Text + "）");
            ConfigStore.Save(_cfg);
        }
        else if (column == "Sound")
        {
            rule.PlaySound = on;
            ConfigStore.Log("设置变更：提醒声音=" + on + "（" + rule.Text + "）");
            ConfigStore.Save(_cfg);
        }
        _gridUpdating = true;
        try { _clockGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value = on; }
        finally { _gridUpdating = false; }
    }

    private void BuildAboutTab(TabPage page)
    {
        var title = new Label
        {
            Text = "Timedis 课堂时钟\n\n面向教学和课堂投影场景的轻量桌面时钟。\n版本 1.0.0",
            AutoSize = true, Location = new Point(24, 20), Font = new Font(Font, FontStyle.Regular),
        };
        page.Controls.Add(title);
        var website = new LinkLabel { Text = "官网：https://txzdmm.github.io/site/", AutoSize = true, Location = new Point(24, 112) };
        website.LinkClicked += (s, e) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://txzdmm.github.io/site/") { UseShellExecute = true }); }
            catch (Exception ex) { ConfigStore.Log("官网链接打开失败：" + ex.Message); }
        };
        page.Controls.Add(website);
        page.Controls.Add(new Label
        {
            Text = "支持的 CMD 命令：\n  timedis setting\n  timedis testclock\n  timedis -pierce [on|off]\n  timedis avoid [on|off]\n  timedis pause10 / pause120 / pauseday\n  timedis exit",
            AutoSize = true, Location = new Point(24, 148), Font = new Font("Consolas", 10f),
        });
    }

    private void EditClockRule(int index)
    {
        ClockRule? current = index < 0 ? null : _cfg.ClockRules[index];
        using var form = new ClockRuleForm(current);
        if (form.ShowDialog(this) != DialogResult.OK) return;
        if (index < 0) _cfg.ClockRules.Add(form.Rule); else _cfg.ClockRules[index] = form.Rule;
        SaveClockRules();
    }

    private void SaveClockRules()
    {
        ConfigStore.Save(_cfg);
        RefreshClockGrid();
    }

    private void RefreshClockGrid()
    {
        if (_clockGrid == null) return;
        _gridUpdating = true;
        try
        {
            _clockGrid.Rows.Clear();
            foreach (var rule in _cfg.ClockRules)
            {
                string day = rule.DayMode == ClockDayMode.EveryDay ? "每天" : rule.DayMode == ClockDayMode.Weekdays ? "工作日" : rule.SpecificDate.ToString("yyyy-MM-dd");
                string seconds = rule.DisplaySeconds == 0 ? "0 秒" : rule.DisplaySeconds + " 秒";
                bool enabled = rule.RepeatMode != ClockRepeatMode.Disabled;
                _clockGrid.Rows.Add(day, TimeSpan.FromMinutes(rule.TimeMinutes).ToString(@"hh\:mm"), rule.Text, seconds,
                    enabled, rule.PlaySound);
            }
        }
        finally
        {
            _gridUpdating = false;
        }
    }

    private void ShowAbout()
    {
        using var about = new AboutForm();
        about.ShowDialog(this);
    }

    private int BuildAppearance(int gy, int gw)
    {
        int leftX = 10;
        int rightX = 490;
        var typography = MakeGroup("时钟文字", leftX, gy, 460);
        var surface = MakeGroup("窗口外观", rightX, gy, 460);
        int x = 16;
        int y = 28;

        AddLabel(typography, "字体：", x, y + 4);
        _fontCombo = AddCombo(typography, x + 58, y, 350);
        PopulateFonts();
        _fontCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.FontName = _fontCombo.Text; _main.ApplyAppearance(); } };
        y += RowH;
        AddLabel(typography, "字号：", x, y + 4);
        _sizeNum = AddNum(typography, x + 58, y, 82, 12, 288, 2);
        _sizeNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.FontSize = (float)_sizeNum.Value; _main.ApplyAppearance(); } };
        AddLabel(typography, "像素", x + 146, y + 4);
        AddLabel(typography, "字重：", x + 210, y + 4);
        _styleCombo = AddCombo(typography, x + 264, y, 110);
        _styleCombo.Items.AddRange(new object[] { "常规", "粗体" });
        _styleCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.FontBold = _styleCombo.SelectedIndex == 1; _main.ApplyAppearance(); } };
        y += RowH;
        AddLabel(typography, "文字颜色：", x, y + 4);
        _textColorBtn = AddColorBtn(typography, x + 76, y, 62);
        _textColorBtn.Text = "选择";
        _textColorBtn.Click += (s, e) => PickColor(c =>
        {
            _cfg.TextColorArgb = c.ToArgb();
            _textColorBtn.BackColor = c;
            _main.ApplyAppearance();
        }, _cfg.TextColor);
        AddLabel(typography, "描边宽度：", x + 154, y + 4);
        _outlineNum = AddNum(typography, x + 230, y, 55, 0, 12, 1);
        _outlineNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.OutlineWidth = (int)_outlineNum.Value; _main.ApplyAppearance(); } };
        AddLabel(typography, "描边色：", x + 296, y + 4);
        _outlineColorBtn = AddColorBtn(typography, x + 354, y, 52);
        _outlineColorBtn.Click += (s, e) => PickColor(c => { _cfg.OutlineColorArgb = c.ToArgb(); _main.ApplyAppearance(); }, _cfg.OutlineColor);
        typography.Height = y + RowH + 4;

        x = 16;
        y = 28;
        AddLabel(surface, "背景：", x, y + 4);
        _bgColorBtn = AddColorBtn(surface, x + 56, y, 56);
        _bgColorBtn.Click += (s, e) => PickColor(c =>
        {
            _cfg.BgColorArgb = (c.ToArgb() & 0xFFFFFF) | unchecked((int)0xFF000000);
            _main.ApplyAppearance();
        }, Color.FromArgb((_cfg.BgColorArgb & 0xFFFFFF) | unchecked((int)0xFF000000)));
        AddLabel(surface, "填充不透明度：", x + 126, y + 4);
        _bgAlphaBar = AddTrack(surface, x + 238, y, 150, 0, 100);
        _bgAlphaBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.BgAlpha = _bgAlphaBar.Value; _bgAlphaLbl.Text = _bgAlphaBar.Value + "%"; _main.ApplyAppearance(); } };
        _bgAlphaLbl = AddLabel(surface, "0%", x + 394, y + 4);
        y += RowH;
        AddLabel(surface, "窗口透明度：", x, y + 4);
        _opacityBar = AddTrack(surface, x + 100, y, 260, 10, 100);
        _opacityBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.Opacity = _opacityBar.Value; _opacityLbl.Text = _opacityBar.Value + "%"; _main.ApplyOpacity(_opacityBar.Value); } };
        _opacityLbl = AddLabel(surface, "100%", x + 366, y + 4);
        y += RowH;
        AddLabel(surface, "窗口缩放：", x, y + 4);
        _scaleBar = AddTrack(surface, x + 82, y, 270, 50, 300);
        _scaleBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowScalePercent = _scaleBar.Value; _scaleLbl.Text = _scaleBar.Value + "%"; _main.ApplyAppearance(); } };
        _scaleLbl = AddLabel(surface, "100%", x + 358, y + 4);
        y += RowH;
        AddLabel(surface, "窗口尺寸（0=自适应）：", x, y + 4);
        _widthNum = AddNum(surface, x + 174, y, 72, 0, 4000, 10);
        _widthNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowWidth = (int)_widthNum.Value; _main.ApplyAppearance(); } };
        AddLabel(surface, "高：", x + 254, y + 4);
        _heightNum = AddNum(surface, x + 282, y, 72, 0, 4000, 10);
        _heightNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowHeight = (int)_heightNum.Value; _main.ApplyAppearance(); } };
        var resetBtn = new Button { Text = "重置", Location = new Point(x + 362, y - 2), Width = 52, Height = 26 };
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
        surface.Controls.Add(resetBtn);
        surface.Height = y + RowH + 4;
        return gy + Math.Max(typography.Height, surface.Height) + 10;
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
        y += RowH;

        // 文字对齐
        AddLabel(g, "时钟文字：", x, y + 4);
        _clockAlignCombo = AddCombo(g, x + 76, y, 110);
        _clockAlignCombo.Items.AddRange(new object[] { "左对齐", "居中", "右对齐" });
        _clockAlignCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.ClockTextAlign = (TextAlignMode)_clockAlignCombo.SelectedIndex;
            ConfigStore.Log("设置变更：时钟文字对齐=" + _clockAlignCombo.Text);
            _main.ApplyDisplayOptions();
        };
        AddLabel(g, "年月日文字：", x + 214, y + 4);
        _dateAlignCombo = AddCombo(g, x + 302, y, 110);
        _dateAlignCombo.Items.AddRange(new object[] { "左对齐", "居中", "右对齐" });
        _dateAlignCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.DateTextAlign = (TextAlignMode)_dateAlignCombo.SelectedIndex;
            ConfigStore.Log("设置变更：年月日文字对齐=" + _dateAlignCombo.Text);
            _main.ApplyDisplayOptions();
        };
        AddLabel(g, "（以时钟窗口宽度为准）", x + 432, y + 4);

        g.Height = y + RowH + 2;
        return gy + g.Height + 10;
    }

    private int BuildFunctions(int gy, int gw)
    {
        var interaction = MakeGroup("交互与显示", 10, gy, 460);
        var clock = MakeGroup("时间与校准", 490, gy, 520);
        int x = 16;
        int y = 28;

        _topCk = AddCheck(interaction, "始终置顶", x, y);
        _topCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyTopmost(_topCk.Checked); };
        _secCk = AddCheck(interaction, "显示秒数", x + 150, y);
        _secCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplySeconds(_secCk.Checked); };
        y += RowH;

        _pierceCk = AddCheck(interaction, "鼠标穿透", x, y);
        _pierceCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            if (_pierceCk.Checked && _avoidCk.Checked)
            {
                _loading = true;
                _avoidCk.Checked = false;
                _loading = false;
            }
            _main.ApplyPierce(_pierceCk.Checked);
        };
        _avoidCk = AddCheck(interaction, "鼠标躲避", x + 180, y);
        _avoidCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            if (_avoidCk.Checked && _pierceCk.Checked)
            {
                _loading = true;
                _pierceCk.Checked = false;
                _loading = false;
            }
            _main.ApplyMouseAvoidance(_avoidCk.Checked);
            if (_avoidSizeNum != null) _avoidSizeNum.Enabled = _avoidCk.Checked;
        };
        AddLabel(interaction, "块大小：", x + 282, y + 4);
        _avoidSizeNum = AddNum(interaction, x + 340, y, 52, 28, 140, 2);
        _avoidSizeNum.Enabled = _cfg.MouseAvoidance;
        _avoidSizeNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.MouseAvoidanceTileSize = (int)_avoidSizeNum.Value; ConfigStore.Save(_cfg); _main.ApplyMouseAvoidance(_cfg.MouseAvoidance); } };
        _autostartCk = AddCheck(interaction, "开机自启", x, y + RowH);
        _autostartCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyAutoStart(_autostartCk.Checked); };
        AddLabel(interaction, "躲避延迟：", x + 140, y + RowH + 4);
        _avoidDelayNum = AddNum(interaction, x + 215, y + RowH, 58, 3, 5, 1);
        _avoidDelayNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.MouseAvoidanceDelaySeconds = (int)_avoidDelayNum.Value; ConfigStore.Save(_cfg); } };
        _multipleCk = AddCheck(interaction, "允许存在多个进程", x, y + RowH * 2);
        _multipleCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.AllowMultipleInstances = _multipleCk.Checked; ConfigStore.Save(_cfg); } };
        interaction.Height = y + RowH * 3 + 4;

        x = 16;
        y = 28;
        AddLabel(clock, "时间制式：", x, y + 4);
        _hourCombo = AddCombo(clock, x + 80, y, 140);
        _hourCombo.Items.AddRange(new object[] { "24 小时制", "12 小时制" });
        _hourCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            bool use24 = _hourCombo.SelectedIndex == 0;
            _cfg.ShowAmPm = !use24 && _ampmCk.Checked;
            _main.Apply24Hour(use24);
        };
        _ampmCk = AddCheck(clock, "显示 AM / PM", x + 250, y);
        _ampmCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.ShowAmPm = _ampmCk.Checked;
            if (_ampmCk.Checked) _cfg.Use24Hour = false;
            ConfigStore.Log("设置变更：显示 AM/PM=" + _cfg.ShowAmPm);
            _main.ApplyDisplayOptions();
            RefreshFromConfig();
        };
        y += RowH;
        _dateCk = AddCheck(clock, "显示年月日", x, y);
        _dateCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.ShowDate = _dateCk.Checked;
            _dateOptionsPanel.Visible = _dateCk.Checked;
            ConfigStore.Log("设置变更：显示年月日=" + _cfg.ShowDate);
            _main.ApplyDisplayOptions();
        };
        _dateOptionsPanel = new Panel { Location = new Point(x + 128, y - 2), Size = new Size(300, 28), Visible = false };
        AddLabel(_dateOptionsPanel, "位置：", 0, 5);
        var datePosCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(50, 2), Width = 110 };
        datePosCombo.Items.AddRange(new object[] { "左侧", "右侧", "上侧", "下侧" });
        datePosCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.DatePosition = (DatePosition)datePosCombo.SelectedIndex; ConfigStore.Save(_cfg); _main.ApplyDisplayOptions(); } };
        _dateOptionsPanel.Controls.Add(datePosCombo);
        _yearCk = AddCheck(_dateOptionsPanel, "年", 170, 3);
        _monthCk = AddCheck(_dateOptionsPanel, "月", 62, 3);
        _dayCk = AddCheck(_dateOptionsPanel, "日", 124, 3);
        _yearCk.CheckedChanged += (s, e) => UpdateDateParts();
        _monthCk.CheckedChanged += (s, e) => UpdateDateParts();
        _dayCk.CheckedChanged += (s, e) => UpdateDateParts();
        clock.Controls.Add(_dateOptionsPanel);
        y += RowH;
        _offscreenCk = AddCheck(clock, "允许时钟部分文字超出屏幕", x, y);
        _offscreenCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.AllowOffscreenText = _offscreenCk.Checked; _main.ApplyDisplayOptions(); } };
        y += RowH;
        AddLabel(clock, "时间校准：", x, y + 4);
        _calibrationCombo = AddCombo(clock, x + 80, y, 190);
        _calibrationCombo.Items.AddRange(new object[] { "以系统时间为准", "默认校准服务器", "自定义校准服务器" });
        _calibrationCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.TimeCalibration = (TimeCalibrationMode)_calibrationCombo.SelectedIndex;
            _serverText.Enabled = _calibrationCombo.SelectedIndex == 2;
            _main.ApplyDisplayOptions();
        };
        _serverText = new TextBox { Location = new Point(x + 280, y), Width = 205, Text = _cfg.TimeServer };
        _serverText.TextChanged += (s, e) => { if (!_loading) { _cfg.TimeServer = _serverText.Text.Trim(); ConfigStore.Save(_cfg); } };
        _serverText.Leave += (s, e) => { if (!_loading && _cfg.TimeCalibration == TimeCalibrationMode.CustomServer) _main.ApplyDisplayOptions(); };
        clock.Controls.Add(_serverText);

        clock.Height = y + RowH + 2;
        return gy + Math.Max(interaction.Height, clock.Height) + 10;
    }

    private void UpdateDateParts()
    {
        if (_loading) return;
        _cfg.ShowYear = _yearCk.Checked;
        _cfg.ShowMonth = _monthCk.Checked;
        _cfg.ShowDay = _dayCk.Checked;
        ConfigStore.Log("设置变更：年月日显示（年=" + _cfg.ShowYear + "，月=" + _cfg.ShowMonth + "，日=" + _cfg.ShowDay + "）");
        _main.ApplyDisplayOptions();
    }

    // ---------------- 控件工厂 ----------------

    private GroupBox MakeGroup(string title, int x, int y, int width)
    {
        var g = new GroupBox { Text = title, Location = new Point(x, y), Width = width, Height = 100 };
        _contentParent.Controls.Add(g);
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
        _cfg.AutoStart = def.AutoStart;
        _cfg.MousePierce = def.MousePierce;
        _cfg.MouseAvoidance = def.MouseAvoidance;
        _cfg.MouseAvoidanceDelaySeconds = def.MouseAvoidanceDelaySeconds;
        _cfg.MouseAvoidanceTileSize = def.MouseAvoidanceTileSize;
        _cfg.ScreenIndex = def.ScreenIndex;
        _cfg.ClockNoticeFromLeft = def.ClockNoticeFromLeft;
        _cfg.NoticeMovesClock = def.NoticeMovesClock;
        _cfg.AllowMultipleInstances = def.AllowMultipleInstances;
        _cfg.ShowAmPm = def.ShowAmPm;
        _cfg.ShowDate = def.ShowDate;
        _cfg.DatePosition = def.DatePosition;
        _cfg.ShowYear = def.ShowYear;
        _cfg.ShowMonth = def.ShowMonth;
        _cfg.ShowDay = def.ShowDay;
        _cfg.AllowOffscreenText = def.AllowOffscreenText;
        _cfg.ClockTextAlign = def.ClockTextAlign;
        _cfg.DateTextAlign = def.DateTextAlign;
        _cfg.TimeCalibration = def.TimeCalibration;
        _cfg.TimeServer = def.TimeServer;
        _cfg.TemporaryDisabledUntil = DateTime.MinValue;
        _cfg.DisabledForDate = DateTime.MinValue;
        _cfg.ClockRules.Clear();
        _main.ApplyAppearance();
        _main.ApplyPosition(true);
        _main.ApplyPierce(_cfg.MousePierce);
        _main.ApplyTopmost(_cfg.Topmost);
        _main.ApplyAutoStart(_cfg.AutoStart);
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
            _avoidCk.Checked = _cfg.MouseAvoidance;
            _avoidDelayNum.Value = JsonMini.Clamp(_cfg.MouseAvoidanceDelaySeconds, 3, 5);
            _autostartCk.Checked = _cfg.AutoStart;
            _hourCombo.SelectedIndex = _cfg.Use24Hour ? 0 : 1;
            _ampmCk.Checked = _cfg.ShowAmPm;
            _dateCk.Checked = _cfg.ShowDate;
            _dateOptionsPanel.Visible = _cfg.ShowDate;
            if (_dateOptionsPanel.Controls.OfType<ComboBox>().FirstOrDefault() is ComboBox datePosCombo)
                datePosCombo.SelectedIndex = (int)_cfg.DatePosition;
            _yearCk.Checked = _cfg.ShowYear;
            _monthCk.Checked = _cfg.ShowMonth;
            _dayCk.Checked = _cfg.ShowDay;
            _offscreenCk.Checked = _cfg.AllowOffscreenText;
            _avoidSizeNum.Value = JsonMini.Clamp(_cfg.MouseAvoidanceTileSize, 28, 140);
            _clockAlignCombo.SelectedIndex = (int)_cfg.ClockTextAlign;
            _dateAlignCombo.SelectedIndex = (int)_cfg.DateTextAlign;
            _multipleCk.Checked = _cfg.AllowMultipleInstances;
            _calibrationCombo.SelectedIndex = (int)_cfg.TimeCalibration;
            _serverText.Text = _cfg.TimeServer;
            _serverText.Enabled = _cfg.TimeCalibration == TimeCalibrationMode.CustomServer;
            _noticeDirection.SelectedIndex = _cfg.ClockNoticeFromLeft ? 0 : 1;
            _noticeMovesCk.Checked = _cfg.NoticeMovesClock;
            RefreshClockGrid();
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

