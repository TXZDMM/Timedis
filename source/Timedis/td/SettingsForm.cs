using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace Timedis;

/// <summary>独立弹窗设置面板：外观 / 位置 / 功能三类配置</summary>
public class SettingsForm : Form
{
    private const int RowH = 32;
    private const int RowTrack = 46;
    private readonly MainForm _main;
    private readonly AppConfig _cfg;
    private bool _loading;
    private bool _gridUpdating;
    private long _logLength = -1;
    private readonly System.Windows.Forms.Timer _posTimer;
    private readonly System.Collections.Generic.List<GroupBox> _layoutGroups = new();
    private readonly System.Collections.Generic.Dictionary<GroupBox, int> _layoutBaseWidth = new();
    private TabControl? _tabs;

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
    private CheckBox _weekCk = null!;
    private Panel _dateOptionsPanel = null!;
    private CheckBox _offscreenCk = null!;
    private CheckBox _multipleCk = null!;
    private CheckBox _shiftCk = null!;
    private NumericUpDown _shiftAmpNum = null!;
    private NumericUpDown _shiftPeriodNum = null!;
    private NumericUpDown _avoidDelayNum = null!;
    private NumericUpDown _avoidSizeNum = null!;
    private ComboBox _calibrationCombo = null!;
    private TextBox _serverText = null!;
    private Label _calibrationStatusLbl = null!;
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
        MinimumSize = new Size(Scaled(1096), Scaled(432));
        StartPosition = FormStartPosition.CenterScreen;
        AutoScroll = false;
        AutoScaleDimensions = new SizeF(96f, 96f);
        // 页面内部全是按 96 DPI 写的绝对像素：关掉自动缩放，改在建完界面后统一按 UiScale 缩一次。
        // 否则 AutoScale 只放大窗框、不放大页面内容，高 DPI 下行距不够、控件互相压住。
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(Scaled(1080), Scaled(384));
        TopMost = true;
        Font = new Font("Microsoft YaHei UI", 9f);

        BuildUi();
        ApplyVisualStyle(this);
        RefreshFromConfig();

        _posTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _posTimer.Tick += (s, e) => SyncPosDisplay();
        _posTimer.Start();
        FormClosed += (s, e) => _posTimer.Stop();
        Shown += (s, e) => { FitWindowToContent(); BringToFront(); Activate(); };
        FitWindowToContent();
    }

    // UI 构建

    private void BuildUi()
    {
        const int gw = 1020;
        var tabs = new TabControl { Location = new Point(Scaled(8), Scaled(8)), Size = new Size(Scaled(1064), Scaled(320)), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        _tabs = tabs;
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
        foreach (TabPage page in tabs.TabPages)
        {
            page.AutoScroll = false;
            DisableHorizontalScroll(page);
        }
        Resize += (s, e) => LayoutGroups();
        Shown += (s, e) => LayoutGroups();
        ScaleBuiltLayout();
        NormalizeRows();
        TightenGroups();
        LayoutGroups();
        FitWindowToContent();

        var footer = new Panel { Dock = DockStyle.Bottom, Height = Scaled(48), Padding = new Padding(Scaled(8), Scaled(7), Scaled(12), Scaled(7)) };
        var okBtn = new Button { Text = "确定", Width = Scaled(86), Dock = DockStyle.Right };
        okBtn.Click += (s, e) => Close();
        var resetBtn = new Button { Text = "恢复默认", Width = Scaled(92), Dock = DockStyle.Right };
        resetBtn.Click += (s, e) => ResetToDefaults();
        var exitBtn = new Button { Text = "退出程序", Width = Scaled(92), Dock = DockStyle.Left };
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
            Dock = DockStyle.Fill, Font = new Font("Microsoft YaHei UI", 9.5f), BackColor = Color.White,
        };
        var refresh = new Button { Text = "刷新", Dock = DockStyle.Bottom, Height = 32 };
        refresh.Click += (s, e) => { _logLength = -1; RefreshLog(); };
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
            if (length == _logLength) return;
            _logLength = length;
            string[] lines = System.IO.File.ReadAllLines(ConfigStore.LogPath);
            Array.Reverse(lines);
            _logText.Text = lines.Length == 0 ? "暂无日志。" : string.Join(Environment.NewLine, lines);
            // 最新的在最上面：每次刷新后回到顶部，不用再往下滑
            _logText.SelectionStart = 0;
            _logText.SelectionLength = 0;
            _logText.ScrollToCaret();
        }
        catch (Exception ex) { _logText.Text = "读取日志失败：" + ex.Message; }
    }

    private void BuildClockTab(TabPage page)
    {
        page.Padding = new Padding(6, 4, 6, 4);

        // 用 TableLayoutPanel 分区：方向 / 列表 / 按钮…
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(2) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));

        var direction = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2) };
        direction.Controls.Add(new Label { Text = "提醒方向：", AutoSize = true, Location = new Point(6, 8) });
        _noticeDirection = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(82, 4), Width = 150 };
        _noticeDirection.Items.AddRange(new object[] { "左侧拉出", "右侧拉出" });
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
        // 与贝塔版一致：按钮给定 28px 高 + 显式居中对齐，避免扁平边框吃掉行高导致文字被裁
        var add = new Button { Text = "新增", Width = 90, Height = 28, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 8, 0) };
        add.Click += (s, e) => EditClockRule(-1);
        var edit = new Button { Text = "修改", Width = 90, Height = 28, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 8, 0) };
        edit.Click += (s, e) => { if (_clockGrid.CurrentRow != null) EditClockRule(_clockGrid.CurrentRow.Index); };
        var delete = new Button { Text = "删除", Width = 90, Height = 28, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 8, 0) };
        delete.Click += (s, e) => { if (_clockGrid.CurrentRow != null) { _cfg.ClockRules.RemoveAt(_clockGrid.CurrentRow.Index); SaveClockRules(); } };
        var test = new Button { Text = "测试", Width = 90, Height = 28, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 8, 0) };
        test.Click += (s, e) => { if (_clockGrid.CurrentRow != null) _main.TestClockRule(_cfg.ClockRules[_clockGrid.CurrentRow.Index]); };
        buttons.Controls.Add(add); buttons.Controls.Add(edit); buttons.Controls.Add(delete); buttons.Controls.Add(test);
        layout.Controls.Add(buttons, 0, 2);

        page.Controls.Add(layout);
        layout.MinimumSize = new Size(0, 260);
    }

    private bool IsCheckColumn(int columnIndex)
        => columnIndex >= 0 && columnIndex < _clockGrid.Columns.Count &&
           _clockGrid.Columns[columnIndex] is DataGridViewCheckBoxColumn;

    /// <summary>列表内勾选「启用 / 声音」时直接改写对应提醒条目并保存</summary>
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
            if (on)
            {
                if (rule.RepeatMode == ClockRepeatMode.Disabled)
                {
                    // 恢复禁用前的模式：原先「仅一次」的规则不能因为重新勾选就变成每天重复
                    var restored = rule.EnabledRepeatMode;
                    if (restored == ClockRepeatMode.Disabled || !Enum.IsDefined(typeof(ClockRepeatMode), restored))
                        restored = ClockRepeatMode.Repeat;
                    rule.RepeatMode = restored;
                    rule.LastTriggeredDate = DateTime.MinValue;
                }
            }
            else if (rule.RepeatMode != ClockRepeatMode.Disabled)
            {
                rule.EnabledRepeatMode = rule.RepeatMode;
                rule.RepeatMode = ClockRepeatMode.Disabled;
            }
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

    /// <summary>下载入口：直接打开搜索页，不在代码里写死具体仓库地址</summary>
    private const string OfficialSearchUrl = "https://search.gitee.com/?q=Timedis";

    /// <summary>版本号统一取自程序集，避免多处硬编码漏改</summary>
    private static string AppVersionText()
        => System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0.0";

    private void BuildAboutTab(TabPage page)
    {
        var title = new Label
        {
            Text = "Timedis 课堂时钟\n\n版本 " + AppVersionText(),
            AutoSize = true, Location = new Point(24, 16), Font = new Font(Font, FontStyle.Regular),
        };
        page.Controls.Add(title);
        var website = new LinkLabel
        {
            Text = "下载：点击此处直接搜索",
            AutoSize = true, Location = new Point(24, 100),
        };
        website.LinkClicked += (s, e) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OfficialSearchUrl) { UseShellExecute = true }); }
            catch (Exception ex) { ConfigStore.Log("下载链接打开失败：" + ex.Message); }
        };
        page.Controls.Add(website);
        string exeName = System.IO.Path.GetFileName(Application.ExecutablePath);
        string cmd = exeName.IndexOf(' ') >= 0 ? "\"" + exeName + "\"" : exeName;
        page.Controls.Add(new Label
        {
            Text = "支持的 CMD 命令（按当前 exe 文件名）：\n  " + cmd + " setting\n  " + cmd + " testclock\n  " + cmd + " -pierce [on|off]\n  " + cmd + " avoid [on|off]\n  " + cmd + " pause10 / pause120 / pauseday\n  " + cmd + " exit",
            AutoSize = true, Location = new Point(24, 128), Font = new Font("Consolas", 10f),
        });
        var uninstall = new Button { Text = "卸载程序", Location = new Point(24, 256), Size = new Size(110, 30) };
        uninstall.Click += (s, e) => ConfirmUninstall();
        page.Controls.Add(uninstall);
    }

    private void ConfirmUninstall()
    {
        var result = MessageBox.Show(this,
            "卸载会删除本版本 Timedis 的程序文件（包括同目录的各框架变体）、设置和开机自启项，确定继续吗？",
            "卸载", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (result != DialogResult.Yes) return;
        try
        {
            Uninstaller.Start();
            _main.CleanExit();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "卸载失败：" + ex.Message, "卸载", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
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
        int selected = _clockGrid.CurrentRow?.Index ?? 0;
        int firstRow = 0;
        // 窗口尚未显示时 DataGridView 没有可显示行，读取…
        try { if (_clockGrid.Rows.Count > 0 && _clockGrid.DisplayedRowCount(false) > 0) firstRow = _clockGrid.FirstDisplayedScrollingRowIndex; }
        catch { firstRow = 0; }
        _gridUpdating = true;
        try
        {
            if (_clockGrid.Rows.Count != _cfg.ClockRules.Count)
            {
                _clockGrid.Rows.Clear();
                for (int i = 0; i < _cfg.ClockRules.Count; i++) _clockGrid.Rows.Add();
            }
            for (int i = 0; i < _cfg.ClockRules.Count; i++)
            {
                var rule = _cfg.ClockRules[i];
                var row = _clockGrid.Rows[i];
                string day = rule.DayMode == ClockDayMode.EveryDay ? "每天" : rule.DayMode == ClockDayMode.Weekdays ? "工作日" : rule.SpecificDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                row.Cells["Day"].Value = day;
                row.Cells["Time"].Value = TimeSpan.FromMinutes(rule.TimeMinutes).ToString(@"hh\:mm");
                row.Cells["Text"].Value = rule.Text;
                row.Cells["Text"].ToolTipText = rule.Text;
                row.Cells["Seconds"].Value = rule.DisplaySeconds + " 秒";
                row.Cells["Enabled"].Value = rule.RepeatMode != ClockRepeatMode.Disabled;
                row.Cells["Sound"].Value = rule.PlaySound;
            }
        }
        finally
        {
            _gridUpdating = false;
        }
        // 保留用户当前选中行与滚动位置，不再每次重置到第一行
        if (_clockGrid.Rows.Count > 0)
        {
            try
            {
                int index = Math.Min(Math.Max(selected, 0), _clockGrid.Rows.Count - 1);
                _clockGrid.CurrentCell = _clockGrid.Rows[index].Cells["Text"];
                if (firstRow >= 0 && _clockGrid.DisplayedRowCount(false) > 0)
                    _clockGrid.FirstDisplayedScrollingRowIndex = Math.Min(firstRow, _clockGrid.Rows.Count - 1);
            }
            catch (InvalidOperationException) { /* 窗口未显示时无显示空间，忽略即可，显示后会自动定位 */ }
        }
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
        _sizeNum = AddNum(typography, x + 58, y, 82, 12, 288, 1);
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
        _outlineColorBtn.Click += (s, e) => PickColor(c =>
        {
            _cfg.OutlineColorArgb = c.ToArgb();
            _outlineColorBtn.BackColor = c;
            _main.ApplyAppearance();
        }, _cfg.OutlineColor);
        typography.Height = y + RowH + 4;

        x = 16;
        y = 28;
        AddLabel(surface, "背景：", x, y + 4);
        _bgColorBtn = AddColorBtn(surface, x + 56, y, 56);
        _bgColorBtn.Click += (s, e) => PickColor(c =>
        {
            _cfg.BgColorArgb = (c.ToArgb() & 0xFFFFFF) | unchecked((int)0xFF000000);
            _bgColorBtn.BackColor = Color.FromArgb((_cfg.BgColorArgb & 0xFFFFFF) | unchecked((int)0xFF000000));
            _main.ApplyAppearance();
        }, Color.FromArgb((_cfg.BgColorArgb & 0xFFFFFF) | unchecked((int)0xFF000000)));
        AddLabel(surface, "填充不透明度：", x + 126, y + 4);
        _bgAlphaBar = AddTrack(surface, x + 238, y, 150, 0, 100);
        _bgAlphaBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.BgAlpha = _bgAlphaBar.Value; _bgAlphaLbl.Text = _bgAlphaBar.Value + "%"; _main.ApplyAppearance(); } };
        _bgAlphaLbl = AddLabel(surface, "0%", x + 394, y + 4);
        y += RowTrack;
        AddLabel(surface, "窗口透明度：", x, y + 4);
        _opacityBar = AddTrack(surface, x + 100, y, 260, 10, 100);
        _opacityBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.Opacity = _opacityBar.Value; _opacityLbl.Text = _opacityBar.Value + "%"; _main.ApplyOpacity(_opacityBar.Value); } };
        _opacityLbl = AddLabel(surface, "100%", x + 366, y + 4);
        y += RowTrack;
        AddLabel(surface, "窗口缩放：", x, y + 4);
        _scaleBar = AddTrack(surface, x + 82, y, 270, 50, 300);
        _scaleBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowScalePercent = _scaleBar.Value; _scaleLbl.Text = _scaleBar.Value + "%"; _main.ApplyAppearance(); } };
        _scaleLbl = AddLabel(surface, "100%", x + 358, y + 4);
        y += RowTrack;
        AddLabel(surface, "窗口尺寸（0=自适应）：", x, y + 4);
        AddLabel(surface, "宽：", x + 164, y + 4);
        _widthNum = AddNum(surface, x + 194, y, 66, 0, 4000, 1);
        _widthNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowWidth = (int)_widthNum.Value; _main.ApplyAppearance(); } };
        AddLabel(surface, "高：", x + 264, y + 4);
        _heightNum = AddNum(surface, x + 292, y, 66, 0, 4000, 1);
        _heightNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowHeight = (int)_heightNum.Value; _main.ApplyAppearance(); } };
        var resetBtn = new Button { Text = "重置", Location = new Point(x + 368, y - 2), Width = 52, Height = 26 };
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
        _screenCombo = AddCombo(g, x + 56, y, 190);
        var screens = Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
            _screenCombo.Items.Add($"屏幕 {i + 1}  ({screens[i].Bounds.Width}×{screens[i].Bounds.Height})");
        _screenCombo.SelectedIndexChanged += (s, e) => { if (!_loading) _main.ApplyScreen(_screenCombo.SelectedIndex); };

        var tl = AddCornerBtn(g, "左上", x + 268, y);
        tl.Click += (s, e) => _main.ApplyPreset(PositionPreset.TopLeft);
        var tr = AddCornerBtn(g, "右上", x + 330, y);
        tr.Click += (s, e) => _main.ApplyPreset(PositionPreset.TopRight);
        var bl = AddCornerBtn(g, "左下", x + 392, y);
        bl.Click += (s, e) => _main.ApplyPreset(PositionPreset.BottomLeft);
        var br = AddCornerBtn(g, "右下", x + 454, y);
        br.Click += (s, e) => _main.ApplyPreset(PositionPreset.BottomRight);
        y += RowH;

        AddLabel(g, "坐标 X：", x, y + 4);
        _xNum = AddNum(g, x + 60, y, 90, -32000, 32000, 1);
        AddLabel(g, "Y：", x + 158, y + 4);
        _yNum = AddNum(g, x + 184, y, 90, -32000, 32000, 1);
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
            // 穿透与躲避互斥：界面上直接禁用，而不是加载时静默改配置
            _avoidCk.Enabled = !_pierceCk.Checked;
            if (_avoidSizeNum != null) _avoidSizeNum.Enabled = _cfg.MouseAvoidance && !_pierceCk.Checked;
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
            _pierceCk.Enabled = !_avoidCk.Checked;
            _main.ApplyMouseAvoidance(_avoidCk.Checked);
            if (_avoidSizeNum != null) _avoidSizeNum.Enabled = _avoidCk.Checked;
        };
        AddLabel(interaction, "块大小：", x + 300, y + 4);
        _avoidSizeNum = AddNum(interaction, x + 356, y, 62, AppConfig.TileSizeMin, AppConfig.TileSizeMax, 1);
        _avoidSizeNum.Enabled = _cfg.MouseAvoidance;
        _avoidSizeNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.MouseAvoidanceTileSize = (int)_avoidSizeNum.Value; ConfigStore.Save(_cfg); } };
        _autostartCk = AddCheck(interaction, "开机自启", x, y + RowH);
        _autostartCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyAutoStart(_autostartCk.Checked); };
        AddLabel(interaction, "躲避延迟：", x + 140, y + RowH + 4);
        _avoidDelayNum = AddNum(interaction, x + 215, y + RowH, 58, AppConfig.AvoidDelayMin, AppConfig.AvoidDelayMax, 1);
        _avoidDelayNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.MouseAvoidanceDelaySeconds = (int)_avoidDelayNum.Value; ConfigStore.Save(_cfg); } };
        _multipleCk = AddCheck(interaction, "允许存在多个进程", x, y + RowH * 2);
        _multipleCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.AllowMultipleInstances = _multipleCk.Checked; ConfigStore.Save(_cfg); } };

        // OLED 防烧屏：LCD 无需开启，默认关闭
        _shiftCk = AddCheck(interaction, "OLED 防烧屏偏移", x, y + RowH * 3);
        _shiftCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.PixelShiftEnabled = _shiftCk.Checked;
            if (_shiftAmpNum != null) _shiftAmpNum.Enabled = _shiftCk.Checked;
            if (_shiftPeriodNum != null) _shiftPeriodNum.Enabled = _shiftCk.Checked;
            ConfigStore.Log("设置变更：防烧屏偏移=" + _shiftCk.Checked);
            ConfigStore.Save(_cfg);
            _main.ApplyPixelShiftSettings();
        };
        AddLabel(interaction, "幅度±：", x + 154, y + RowH * 3 + 4);
        _shiftAmpNum = AddNum(interaction, x + 208, y + RowH * 3, 44, 1, 2, 1);
        _shiftAmpNum.Enabled = _cfg.PixelShiftEnabled;
        _shiftAmpNum.ValueChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.PixelShiftAmplitude = (int)_shiftAmpNum.Value;
            ConfigStore.Save(_cfg);
            _main.ApplyPixelShiftSettings();
        };
        AddLabel(interaction, "周期(s)：", x + 258, y + RowH * 3 + 4);
        _shiftPeriodNum = AddNum(interaction, x + 320, y + RowH * 3, 56, 20, 300, 1);
        _shiftPeriodNum.Enabled = _cfg.PixelShiftEnabled;
        _shiftPeriodNum.ValueChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.PixelShiftIntervalSeconds = (int)_shiftPeriodNum.Value;
            ConfigStore.Save(_cfg);
            _main.ApplyPixelShiftSettings();
        };

        interaction.Height = y + RowH * 4 + 4;

        x = 16;
        y = 28;
        AddLabel(clock, "时间制式：", x, y + 4);
        _hourCombo = AddCombo(clock, x + 80, y, 140);
        _hourCombo.Items.AddRange(new object[] { "24 小时制", "12 小时制" });
        _hourCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            bool use24 = _hourCombo.SelectedIndex == 0;
            // 24 小时制下 AM/PM 无意义：置灰但保留用户在上次 12 小时制时的选择
            _ampmCk.Enabled = !use24;
            _main.Apply24Hour(use24);
        };
        _ampmCk = AddCheck(clock, "显示 AM / PM", x + 250, y);
        _ampmCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.ShowAmPm = _ampmCk.Checked;
            if (_ampmCk.Checked && _cfg.Use24Hour)
            {
                // 勾 AM/PM 自动切到 12 小时制，避免出现「24 小时制 +…
                _cfg.Use24Hour = false;
            }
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
        _dateOptionsPanel = new Panel { Location = new Point(x + 128, y - 2), Size = new Size(348, 28), Visible = false };
        AddLabel(_dateOptionsPanel, "位置：", 0, 5);
        var datePosCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(48, 2), Width = 100 };
        datePosCombo.Items.AddRange(new object[] { "左侧", "右侧", "上侧", "下侧" });
        datePosCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.DatePosition = (DatePosition)datePosCombo.SelectedIndex; ConfigStore.Save(_cfg); _main.ApplyDisplayOptions(); } };
        _dateOptionsPanel.Controls.Add(datePosCombo);
        _yearCk = AddCheck(_dateOptionsPanel, "年", 160, 3);
        _monthCk = AddCheck(_dateOptionsPanel, "月", 202, 3);
        _dayCk = AddCheck(_dateOptionsPanel, "日", 244, 3);
        _weekCk = AddCheck(_dateOptionsPanel, "星期", 286, 3);
        _yearCk.CheckedChanged += (s, e) => UpdateDateParts();
        _monthCk.CheckedChanged += (s, e) => UpdateDateParts();
        _dayCk.CheckedChanged += (s, e) => UpdateDateParts();
        _weekCk.CheckedChanged += (s, e) => UpdateDateParts();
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
            _main.ApplyCalibrationSettings();
        };
        _serverText = new TextBox { Location = new Point(x + 280, y), Width = 205, Text = _cfg.TimeServer };
        _serverText.TextChanged += (s, e) => { if (!_loading) { _cfg.TimeServer = _serverText.Text.Trim(); ConfigStore.Save(_cfg); } };
        _serverText.Leave += (s, e) => { if (!_loading && _cfg.TimeCalibration == TimeCalibrationMode.CustomServer) _main.ApplyCalibrationSettings(); };
        clock.Controls.Add(_serverText);
        y += RowH;
        _calibrationStatusLbl = new Label
        {
            Text = "校准状态：--", AutoSize = false, AutoEllipsis = true, Size = new Size(480, 20),
            ForeColor = Color.Gray, Location = new Point(x, y + 4),
        };
        clock.Controls.Add(_calibrationStatusLbl);

        clock.Height = y + RowH + 2;
        return gy + Math.Max(interaction.Height, clock.Height) + 10;
    }

    private void UpdateDateParts()
    {
        if (_loading) return;
        _cfg.ShowYear = _yearCk.Checked;
        _cfg.ShowMonth = _monthCk.Checked;
        _cfg.ShowDay = _dayCk.Checked;
        _cfg.ShowWeekday = _weekCk.Checked;
        ConfigStore.Log("设置变更：年月日显示（年=" + _cfg.ShowYear + "，月=" + _cfg.ShowMonth + "，日=" + _cfg.ShowDay + "，星期=" + _cfg.ShowWeekday + "）");
        _main.ApplyDisplayOptions();
    }

    // 控件工厂

    private GroupBox MakeGroup(string title, int x, int y, int width)
    {
        var g = new GroupBox { Text = title, Location = new Point(x, y), Width = width, Height = 100 };
        _contentParent.Controls.Add(g);
        _layoutGroups.Add(g);
        _layoutBaseWidth[g] = width;
        return g;
    }

    /// <summary>按当前 DPI 缩放页面内的绝对像素布局（96 DPI 为基准，100% 时原样不动）</summary>
    private void ScaleBuiltLayout()
    {
        if (_tabs == null) return;
        float s = UiScale();
        if (Math.Abs(s - 1f) < 0.001f) return;
        foreach (TabPage page in _tabs.TabPages) ScaleLayoutChildren(page, s);
    }

    private static void ScaleLayoutChildren(Control parent, float s)
    {
        foreach (Control c in parent.Controls)
        {
            c.Location = new Point((int)Math.Round(c.Location.X * s), (int)Math.Round(c.Location.Y * s));
            if (!c.AutoSize)
            {
                int w = (int)Math.Round(c.Width * s);
                int h = (int)Math.Round(c.Height * s);
                // 组合框/数字框的高度由字体度量决定，写死会在高 DPI 下把文字切掉
                if (c is ComboBox || c is NumericUpDown) c.Width = w;
                else c.Size = new Size(w, Math.Max(c.Height, h));
            }
            if (c.HasChildren) ScaleLayoutChildren(c, s);
        }
    }

    /// <summary>按行带把控件垂直居中：先按原始坐标聚类成行，含滑块的行用 46px，其余 32px</summary>
    private void NormalizeRows()
    {
        const int top = 28;
        foreach (var g in _layoutGroups)
        {
            var items = g.Controls.Cast<Control>().OrderBy(c => c.Top).ToList();
            int y = top;
            int i = 0;
            while (i < items.Count)
            {
                int bandTop = items[i].Top;
                int j = i;
                bool hasTrack = false;
                while (j < items.Count && items[j].Top - bandTop <= Scaled(8))
                {
                    if (items[j] is TrackBar) hasTrack = true;
                    j++;
                }
                int bandH = hasTrack ? Scaled(RowTrack) : Scaled(RowH);
                for (int k = i; k < j; k++)
                {
                    int offset = (bandH - items[k].Height) / 2;
                    if (offset < 0) offset = 0;
                    items[k].Top = y + offset;
                }
                y += bandH;
                i = j;
            }
        }
    }

    /// <summary>同一页并排的分组统一高度（取最高者），避免两个组框底边一高一低</summary>
    private void EqualizeGroupHeights()
    {
        if (_tabs == null) return;
        foreach (TabPage page in _tabs.TabPages)
        {
            var groups = _layoutGroups.Where(x => x.Parent == page).ToList();
            if (groups.Count < 2) continue;
            int max = groups.Max(x => x.Height);
            foreach (var g in groups) g.Height = max;
        }
    }

    /// <summary>窗口拉伸/缩小时按列重新分配组框宽度，避免控件被裁在窗口外</summary>
    private void LayoutGroups()
    {
        if (_tabs == null) return;
        int margin = Scaled(10), gap = Scaled(10), minColumn = Scaled(320);
        foreach (TabPage page in _tabs.TabPages)
        {
            var groups = _layoutGroups.Where(g => g.Parent == page).OrderBy(g => g.Left).ToList();
            if (groups.Count == 0) continue;
            int columns = groups.Count;
            int available = page.ClientSize.Width - margin * 2 - gap * (columns - 1);
            if (available < minColumn * columns) available = minColumn * columns;
            // 按原始宽度比例分配，保持各列内容的相对布局不被压扁
            int totalBase = 0;
            foreach (var g in groups) totalBase += Math.Max(1, _layoutBaseWidth.TryGetValue(g, out int bw) ? bw : g.Width);
            int left = margin;
            foreach (var g in groups)
            {
                int baseW = Math.Max(1, _layoutBaseWidth.TryGetValue(g, out int bw) ? bw : g.Width);
                int w = Math.Max(minColumn, available * baseW / Math.Max(1, totalBase));
                g.Left = left;
                g.Width = w;
                left += w + gap;
            }
            // 紧凑版：不把组框拉到页底，保持内容高度，避免底部留白
        }
    }


    /// <summary>紧凑版：把每个分组框收成内容高度，去掉组框内部的下部空白</summary>
    private void TightenGroups()
    {
        foreach (var g in _layoutGroups)
        {
            int bottom = 0;
            foreach (Control c in g.Controls)
                bottom = Math.Max(bottom, c.Bottom);
            int h = Math.Max(48, bottom + 8);
            if (g.Height != h) g.Height = h;
        }
    }

    /// <summary>当前 DPI 相对 96 DPI 的缩放比；布局常量必须一起缩放，否则高 DPI 下窗口高度会被算小</summary>
    private float UiScale()
    {
        // 关掉 AutoScale 后 CurrentAutoScaleDimensions 可能恒等于 96，直接问屏幕更可靠
        try
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                if (g.DpiX > 0) return g.DpiX / 96f;
            }
        }
        catch { }
        SizeF current = CurrentAutoScaleDimensions;
        if (current.Width <= 0) return 1f;
        return current.Width / 96f;
    }

    private int Scaled(int px) => (int)Math.Round(px * UiScale());

    /// <summary>紧凑版：窗高收到内容实际底边，页签高度随内容走</summary>
    private void FitWindowToContent()
    {
        if (_tabs == null || _tabs.TabPages.Count == 0) return;
        int need = 0;
        foreach (TabPage page in _tabs.TabPages)
            need = Math.Max(need, MeasurePageHeight(page));
        if (need <= 0) return;
        int margin = Scaled(8);
        int tabH = need + Scaled(28);
        int totalH = tabH + Scaled(48) + Scaled(12);
        if (Math.Abs(ClientSize.Height - totalH) > 2)
            ClientSize = new Size(ClientSize.Width, totalH);
        // 保持四边锚定，最大化/拉伸时页签跟随窗口；初始高度在这里显式收紧
        _tabs.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _tabs.Bounds = new Rectangle(margin, margin,
            Math.Max(1, ClientSize.Width - margin * 2), tabH);
        MinimumSize = new Size(Scaled(1096), totalH + Scaled(40));
    }

    /// <summary>按页面实际内容测量高度；Dock=Fill 的表格/日志框不能拿自身高度反推内容高度</summary>
    private int MeasurePageHeight(TabPage page)
    {
        if (page.Text == "时钟" || page.Text == "日志") return Scaled(288);
        var groups = _layoutGroups.Where(g => g.Parent == page).ToList();
        if (groups.Count > 0) return groups.Max(g => g.Bottom) + Scaled(8);
        int bottom = 0;
        foreach (Control c in page.Controls)
            if (c.Visible) bottom = Math.Max(bottom, c.Bottom);
        return Math.Max(Scaled(48), bottom + Scaled(8));
    }

    /// <summary>统一浅色扁平视觉：浅灰底配白色分组与输入框，边框、文字对比明确…</summary>
    private static void ApplyVisualStyle(Control root)
    {
        var back = Color.FromArgb(0xF3, 0xF3, 0xF3);
        var surface = Color.White;
        var fore = Color.FromArgb(0x1B, 0x1B, 0x1B);
        var foreSoft = Color.FromArgb(0x55, 0x55, 0x55);
        var border = Color.FromArgb(0xA6, 0xA6, 0xA6);
        var inputBack = Color.White;
        var inputFore = Color.FromArgb(0x1B, 0x1B, 0x1B);

        root.BackColor = back;
        root.ForeColor = fore;
        StyleTree(root, back, surface, fore, foreSoft, border, inputBack, inputFore);
    }

    private static void StyleTree(Control c, Color back, Color surface, Color fore, Color foreSoft,
        Color border, Color inputBack, Color inputFore)
    {
        foreach (Control child in c.Controls)
        {
            switch (child)
            {
                case TabPage tp:
                    tp.BackColor = back; tp.ForeColor = fore;
                    break;
                case GroupBox g:
                    g.BackColor = surface; g.ForeColor = fore;
                    break;
                case Panel pl:
                    pl.BackColor = surface; pl.ForeColor = fore;
                    break;
                case Label lb:
                    lb.BackColor = Color.Transparent;
                    lb.ForeColor = lb.ForeColor == Color.Gray || lb.ForeColor == Color.Empty ? foreSoft : fore;
                    break;
                case ComboBox cb:
                    // 不能用 FlatStyle.Flat：扁平下拉框的边框是用父容器背景色画的，
                    // 白底分组框上等于把边框画成白色，只剩一个悬空的箭头按钮
                    cb.BackColor = inputBack; cb.ForeColor = inputFore;
                    break;
                case NumericUpDown n:
                    n.BackColor = inputBack; n.ForeColor = inputFore;
                    n.BorderStyle = BorderStyle.FixedSingle;
                    n.TextAlign = HorizontalAlignment.Right;
                    break;
                case TextBox tb:
                    tb.BackColor = inputBack; tb.ForeColor = inputFore;
                    tb.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case CheckBox ck:
                    ck.BackColor = surface; ck.ForeColor = fore;
                    ck.FlatStyle = FlatStyle.Flat;
                    break;
                case Button b:
                    b.FlatStyle = FlatStyle.Flat;
                    if (b.Tag as string != "swatch")
                    {
                        b.BackColor = surface;
                        b.ForeColor = fore;
                    }
                    b.FlatAppearance.BorderColor = border;
                    b.FlatAppearance.BorderSize = 1;
                    break;
            }
            StyleTree(child, back, surface, fore, foreSoft, border, inputBack, inputFore);
        }
    }
    /// <summary>关闭页内多余的横向滚动条（纵向滚动保留）</summary>
    private static void DisableHorizontalScroll(Control c)
    {
        var prop = typeof(ScrollableControl).GetProperty("HScroll",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (prop != null && prop.CanWrite) prop.SetValue(c, false, null);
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
        var b = new Button { Location = new Point(x, y), Width = width, Height = 26, FlatStyle = FlatStyle.Flat, Tag = "swatch" };
        b.FlatAppearance.BorderColor = Color.Gray;
        parent.Controls.Add(b);
        return b;
    }

    private static TrackBar AddTrack(Control parent, int x, int y, int width, int min, int max)
    {
        var t = new TrackBar
        {
            Location = new Point(x, y),
            Width = width,
            Height = 45,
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
        var b = new Button { Text = text, Location = new Point(x, y), Width = 56, Height = 26 };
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

    /// <summary>把全部配置恢复为出厂默认，并实时应用</summary>
    private void ResetToDefaults()
    {
        var def = new AppConfig();
        // 整体按公开属性复制：以后新增配置项，「恢复默认」自动覆盖，不会再逐字段手写漏项
        foreach (var prop in typeof(AppConfig).GetProperties(
                     System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!prop.CanRead || !prop.CanWrite) continue;
            prop.SetValue(_cfg, prop.GetValue(def, null), null);
        }
        _cfg.TemporaryDisabledUntil = DateTime.MinValue;
        _cfg.DisabledForDate = DateTime.MinValue;
        ConfigStore.Save(_cfg);
        _main.ApplyAppearance();
        _main.ApplyDisplayOptions();
        _main.ApplyCalibrationSettings();
        _main.ApplyPosition(true);
        _main.ApplyPierce(_cfg.MousePierce);
        _main.ApplyTopmost(_cfg.Topmost);
        _main.ApplyAutoStart(_cfg.AutoStart);
        _main.ApplyPixelShiftSettings();
        _main.ApplyMouseAvoidance(_cfg.MouseAvoidance);
        _main.ApplyResetRuntimeState();
        RefreshFromConfig();
    }

    // 配置同步

    /// <summary>从配置刷新控件显示（命令行/外部修改时同步），_loading 防回环</summary>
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
            _shiftCk.Checked = _cfg.PixelShiftEnabled;
            _shiftAmpNum.Value = JsonMini.Clamp(_cfg.PixelShiftAmplitude, 1, 2);
            _shiftPeriodNum.Value = JsonMini.Clamp(_cfg.PixelShiftIntervalSeconds, 20, 300);
            _shiftAmpNum.Enabled = _cfg.PixelShiftEnabled;
            _shiftPeriodNum.Enabled = _cfg.PixelShiftEnabled;
            _pierceCk.Checked = _cfg.MousePierce;
            _avoidCk.Checked = _cfg.MouseAvoidance;
            _avoidCk.Enabled = !_cfg.MousePierce;
            _pierceCk.Enabled = !_cfg.MouseAvoidance;
            _avoidDelayNum.Value = JsonMini.Clamp(_cfg.MouseAvoidanceDelaySeconds, AppConfig.AvoidDelayMin, AppConfig.AvoidDelayMax);
            _autostartCk.Checked = _cfg.AutoStart;
            _hourCombo.SelectedIndex = _cfg.Use24Hour ? 0 : 1;
            _ampmCk.Checked = _cfg.ShowAmPm;
            _ampmCk.Enabled = !_cfg.Use24Hour;
            _dateCk.Checked = _cfg.ShowDate;
            _dateOptionsPanel.Visible = _cfg.ShowDate;
            if (_dateOptionsPanel.Controls.OfType<ComboBox>().FirstOrDefault() is ComboBox datePosCombo)
                datePosCombo.SelectedIndex = (int)_cfg.DatePosition;
            _yearCk.Checked = _cfg.ShowYear;
            _monthCk.Checked = _cfg.ShowMonth;
            _dayCk.Checked = _cfg.ShowDay;
            _weekCk.Checked = _cfg.ShowWeekday;
            _offscreenCk.Checked = _cfg.AllowOffscreenText;
            _avoidSizeNum.Value = JsonMini.Clamp(_cfg.MouseAvoidanceTileSize, AppConfig.TileSizeMin, AppConfig.TileSizeMax);
            _avoidSizeNum.Enabled = _cfg.MouseAvoidance && !_pierceCk.Checked;
            _clockAlignCombo.SelectedIndex = (int)_cfg.ClockTextAlign;
            _dateAlignCombo.SelectedIndex = (int)_cfg.DateTextAlign;
            _multipleCk.Checked = _cfg.AllowMultipleInstances;
            _calibrationCombo.SelectedIndex = (int)_cfg.TimeCalibration;
            _serverText.Text = _cfg.TimeServer;
            _serverText.Enabled = _cfg.TimeCalibration == TimeCalibrationMode.CustomServer;
            _calibrationStatusLbl.Text = "校准状态：" + _main.CalibrationStatus;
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
        // 用户正在输入坐标时不要被 300ms 定时器覆盖，否则键入的数字会被弹回当前位置
        if (_loading || _xNum.ContainsFocus || _yNum.ContainsFocus) return;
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




