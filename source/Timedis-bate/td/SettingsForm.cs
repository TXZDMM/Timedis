using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace Timedis;

/// <summary>独立弹窗设置面板：外观 / 位置 / 功能 / 时钟 / 扩展 / 关于 / 日志</summary>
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
    private readonly System.Collections.Generic.Dictionary<GroupBox, FlowLayoutPanel> _groupContent = new();
    private readonly System.Collections.Generic.Dictionary<GroupBox, System.Collections.Generic.List<int>> _groupRowHeights = new();
    private TabControl? _tabs;

    // Beta 扩展页控件（提升为字段：RefreshFromConfig /…
    private CheckBox _betaFullCk = null!, _betaVideoCk = null!, _betaClassCk = null!,
                     _betaAdaptiveCk = null!, _betaHideCk = null!, _betaWrapCk = null!;
    private ComboBox _betaCornerCombo = null!;
    private NumericUpDown _betaAvoidOffsetNum = null!, _betaBgWNum = null!, _betaBgHNum = null!;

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
    private ComboBox _themeCombo = null!;
    private System.Windows.Forms.Timer _logTimer = null!;

    public SettingsForm(MainForm main)
    {
        _main = main;
        _cfg = main.Config;
        Text = "Timedis-bate 设置";
        // 窗口可调整大小，但设置最小尺寸，避免列表被压缩到看不全
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        MinimumSize = new Size(1096, 540);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScroll = false;
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1080, 492);
        TopMost = true;
        Font = new Font("Microsoft YaHei UI", 9f);

        BuildUi();
        ApplyTheme();
        RefreshFromConfig();

        _posTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _posTimer.Tick += (s, e) => SyncPosDisplay();
        _posTimer.Start();
        FormClosed += (s, e) => _posTimer.Stop();
        Resize += (s, e) => { };
        // 紧凑版：窗口高度按内容收紧，不再把分组框拉到页底，避免底部一大片留白
        Shown += (s, e) => { FitWindowToContent(); BringToFront(); Activate(); };
        FitWindowToContent();
    }

    // UI 构建

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8, 8, 8, 8),
            Margin = new Padding(0),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
        Controls.Add(root);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        _tabs = tabs;
        var appearancePage = new TabPage("外观");
        var positionPage = new TabPage("位置");
        var functionPage = new TabPage("功能");
        var clockPage = new TabPage("时钟");
        var betaPage = new TabPage("扩展");
        var aboutPage = new TabPage("关于");
        var logPage = new TabPage("日志");
        tabs.TabPages.AddRange(new[] { appearancePage, positionPage, functionPage, clockPage, betaPage, aboutPage, logPage });
        root.Controls.Add(tabs, 0, 0);

        BuildAppearance(appearancePage);
        BuildPosition(positionPage);
        BuildFunctions(functionPage);
        BuildClockTab(clockPage);
        BuildBetaTab(betaPage);
        BuildAboutTab(aboutPage);
        BuildLogTab(logPage);

        foreach (TabPage page in tabs.TabPages)
        {
            page.AutoScroll = true;
            DisableHorizontalScroll(page);
        }

        CenterRows();
        FitGroupHeights();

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
        root.Controls.Add(footer, 0, 1);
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
            Dock = DockStyle.Fill, Font = new Font("Microsoft YaHei UI", 9.5f),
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
        // 用 TableLayoutPanel 分区：方向 / 列表 / 按钮…
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(2) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));

        var direction = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2) };
        direction.Controls.Add(new Label { Text = "提醒方向：", AutoSize = true, Location = new Point(6, 8) });
        _noticeDirection = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(96, 4), Width = 150 };
        _noticeDirection.Items.AddRange(new object[] { "左侧拉出", "右侧拉出" });
        _noticeDirection.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.ClockNoticeFromLeft = _noticeDirection.SelectedIndex == 0; ConfigStore.Save(_cfg); _main.ApplyDisplayOptions(); } };
        direction.Controls.Add(_noticeDirection);
        _noticeMovesCk = new CheckBox { Text = "时钟随面板一起移动", AutoSize = true, Location = new Point(258, 7) };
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
            AllowUserToResizeRows = false, BorderStyle = BorderStyle.FixedSingle, RowTemplate = { Height = 28 },
        };

        string[] names = { "Day", "Time", "Text", "Effect", "Seconds" };
        string[] headers = { "天", "时间", "文本", "动效", "显示秒数" };
        int[] weights = { 52, 50, 130, 85, 80 };
        for (int i = 0; i < names.Length; i++)
        {
            var col = new DataGridViewTextBoxColumn
            {
                Name = names[i], HeaderText = headers[i], FillWeight = weights[i], ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            };
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            _clockGrid.Columns.Add(col);
        }

        // 启用 / 声音 改为列表内勾选（替代原先的「启用所选」按钮与文字列）
        _clockGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Enabled", HeaderText = "启用", Width = 48,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            FalseValue = false, TrueValue = true,
        });
        _clockGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Sound", HeaderText = "声音", Width = 48,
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

    /// <summary>官网入口：直接打开搜索页，不在代码里写死具体仓库地址</summary>
    private const string OfficialSearchUrl = "https://search.gitee.com/?q=Timedis";

    /// <summary>版本号统一取自程序集，避免多处硬编码漏改</summary>
    private static string AppVersionText()
        => System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0.0";

    private void BuildAboutTab(TabPage page)
    {
        var title = new Label
        {
            Text = "Timedis-bate 课堂时钟\n\n版本 " + AppVersionText(),
            AutoSize = true, Location = new Point(24, 20), Font = new Font(Font, FontStyle.Regular),
        };
        page.Controls.Add(title);
        var website = new LinkLabel
        {
            Text = "下载：点击此处直接搜索",
            AutoSize = true, Location = new Point(24, 112),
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
            AutoSize = true, Location = new Point(24, 148), Font = new Font("Consolas", 10f),
        });
        var uninstall = new Button { Text = "卸载程序", Location = new Point(24, 272), Size = new Size(110, 30) };
        uninstall.Click += (s, e) => ConfirmUninstall();
        page.Controls.Add(uninstall);
    }

    private void ConfirmUninstall()
    {
        var result = MessageBox.Show(this,
            "卸载会删除本版本 Timedis-bate 的程序文件（包括同目录的各框架变体）、设置和开机自启项，确定继续吗？",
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
        using var form = new ClockRuleForm(current, _cfg.ThemeMode);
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
        if (_clockGrid.Rows.Count > 0 && _clockGrid.IsHandleCreated && _clockGrid.DisplayedRowCount(false) > 0)
        {
            try { firstRow = _clockGrid.FirstDisplayedScrollingRowIndex; } catch { firstRow = 0; }
        }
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
                string effect = EffectBadge(rule);
                row.Cells["Effect"].Value = effect;
                row.Cells["Effect"].ToolTipText = effect;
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
        if (_clockGrid.Rows.Count > 0 && _clockGrid.IsHandleCreated && _clockGrid.ClientSize.Height > 0)
        {
            try
            {
                int index = Math.Min(Math.Max(selected, 0), _clockGrid.Rows.Count - 1);
                _clockGrid.CurrentCell = _clockGrid.Rows[index].Cells["Text"];
                if (firstRow >= 0)
                    _clockGrid.FirstDisplayedScrollingRowIndex = Math.Min(firstRow, _clockGrid.Rows.Count - 1);
            }
            catch (InvalidOperationException) { /* 布局期/最小化时滚动位置暂不回填，显示后由后续刷新处理 */ }
        }
    }

    /// <summary>列表「动效」列：用简短标记汇总该条提醒开启的动效</summary>
    private static string EffectBadge(ClockRule r)
    {
        var parts = new System.Collections.Generic.List<string>();
        if (r.RepeatNotice) parts.Add("循环");
        if (r.CharByChar) parts.Add("逐字");
        if (r.BannerScroll) parts.Add("横幅");
        if (r.PlaySound && !string.IsNullOrWhiteSpace(r.CustomSoundFile)) parts.Add("提示音");
        if (r.CmdAfterNotice) parts.Add("命令");
        return string.Join("·", parts);
    }

    // 外观页

    private void BuildAppearance(TabPage page)
    {
        var body = NewBody(page);
        var cols = NewColumns(body, 2);
        var typography = NewGroup(cols, 0, "时钟文字");
        var surface = NewGroup(cols, 1, "窗口外观");

        // 行：字体
        var row1 = NewRow(typography, RowH);
        AddLabel(row1, "字体：", 58);
        _fontCombo = AddCombo(row1, 350);
        PopulateFonts();
        _fontCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.FontName = _fontCombo.Text; _main.ApplyAppearance(); } };

        // 行：字号 / 字重
        var row2 = NewRow(typography, RowH);
        AddLabel(row2, "字号：", 58);
        _sizeNum = AddNum(row2, 82, 12, 288, 1);
        _sizeNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.FontSize = (float)_sizeNum.Value; _main.ApplyAppearance(); } };
        AddSpanLabel(row2, "像素", 64);
        AddLabel(row2, "字重：", 64);
        _styleCombo = AddCombo(row2, 110);
        _styleCombo.Items.AddRange(new object[] { "常规", "粗体" });
        _styleCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.FontBold = _styleCombo.SelectedIndex == 1; _main.ApplyAppearance(); } };

        // 行：文字颜色 / 描边
        var row3 = NewRow(typography, RowH);
        AddLabel(row3, "文字颜色：", 76);
        _textColorBtn = AddColorBtn(row3, 62);
        _textColorBtn.Text = "选择";
        _textColorBtn.Click += (s, e) => PickColor(c =>
        {
            _cfg.TextColorArgb = c.ToArgb();
            _textColorBtn.BackColor = c;
            _main.ApplyAppearance();
        }, _cfg.TextColor);
        AddLabel(row3, "描边宽度：", 78);
        _outlineNum = AddNum(row3, 55, 0, 12, 1);
        _outlineNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.OutlineWidth = (int)_outlineNum.Value; _main.ApplyAppearance(); } };
        AddLabel(row3, "描边色：", 56);
        _outlineColorBtn = AddColorBtn(row3, 52);
        _outlineColorBtn.Click += (s, e) => PickColor(c =>
        {
            _cfg.OutlineColorArgb = c.ToArgb();
            _outlineColorBtn.BackColor = c;
            _main.ApplyAppearance();
        }, _cfg.OutlineColor);

        // 行：界面主题
        var row4 = NewRow(typography, RowH);
        AddLabel(row4, "界面主题：", 96);
        _themeCombo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, Margin = new Padding(0, 0, 8, 0) };
        _themeCombo.Items.AddRange(new object[] { "跟随系统", "浅色", "深色" });
        _themeCombo.SelectedIndex = _cfg.ThemeMode;
        _themeCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.ThemeMode = _themeCombo.SelectedIndex;
            ConfigStore.Save(_cfg);
            ApplyTheme();
        };
        row4.Controls.Add(_themeCombo);

        // 行：换行
        var row5 = NewRow(typography, RowH);
        _betaWrapCk = AddCheck(row5, "多行文字自动换行");
        _betaWrapCk.Checked = _cfg.WrapText;
        _betaWrapCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.WrapText = _betaWrapCk.Checked; ConfigStore.Save(_cfg); _main.ApplyNoticeSettings(); } };

        // 行：纯背景尺寸
        var row6 = NewRow(typography, RowH);
        AddLabel(row6, "纯背景尺寸：", 110);
        AddSpanLabel(row6, "宽", 24);
        _betaBgWNum = AddNum(row6, 60, 0, 3000, 1);
        _betaBgWNum.Value = JsonMini.Clamp(_cfg.PlainBgWidth, 0, 3000);
        _betaBgWNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.PlainBgWidth = (int)_betaBgWNum.Value; ConfigStore.Save(_cfg); _main.ApplyDisplayOptions(); } };
        AddSpanLabel(row6, "高", 24);
        _betaBgHNum = AddNum(row6, 60, 0, 3000, 1);
        _betaBgHNum.Value = JsonMini.Clamp(_cfg.PlainBgHeight, 0, 3000);
        _betaBgHNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.PlainBgHeight = (int)_betaBgHNum.Value; ConfigStore.Save(_cfg); _main.ApplyDisplayOptions(); } };

        // 行：背景 / 填充不透明度
        var sRow1 = NewRow(surface, RowTrack);
        AddLabel(sRow1, "背景：", 56);
        _bgColorBtn = AddColorBtn(sRow1, 56);
        _bgColorBtn.Click += (s, e) => PickColor(c =>
        {
            _cfg.BgColorArgb = (c.ToArgb() & 0xFFFFFF) | unchecked((int)0xFF000000);
            _bgColorBtn.BackColor = Color.FromArgb((_cfg.BgColorArgb & 0xFFFFFF) | unchecked((int)0xFF000000));
            _main.ApplyAppearance();
        }, Color.FromArgb((_cfg.BgColorArgb & 0xFFFFFF) | unchecked((int)0xFF000000)));
        AddLabel(sRow1, "填充不透明度：", 96);
        _bgAlphaBar = AddTrack(sRow1, 150, 0, 100);
        _bgAlphaBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.BgAlpha = _bgAlphaBar.Value; _bgAlphaLbl.Text = _bgAlphaBar.Value + "%"; _main.ApplyAppearance(); } };
        _bgAlphaLbl = AddSpanLabel(sRow1, "0%", 46);

        // 行：窗口透明度
        var sRow2 = NewRow(surface, RowTrack);
        AddLabel(sRow2, "窗口透明度：", 84);
        _opacityBar = AddTrack(sRow2, 250, 10, 100);
        _opacityBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.Opacity = _opacityBar.Value; _opacityLbl.Text = _opacityBar.Value + "%"; _main.ApplyOpacity(_opacityBar.Value); } };
        _opacityLbl = AddSpanLabel(sRow2, "100%", 46);

        // 行：窗口缩放
        var sRow3 = NewRow(surface, RowTrack);
        AddLabel(sRow3, "窗口缩放：", 76);
        _scaleBar = AddTrack(sRow3, 250, 50, 300);
        _scaleBar.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowScalePercent = _scaleBar.Value; _scaleLbl.Text = _scaleBar.Value + "%"; _main.ApplyAppearance(); } };
        _scaleLbl = AddSpanLabel(sRow3, "100%", 46);

        // 行：窗口尺寸
        var sRow4 = NewRow(surface, RowH);
        AddLabel(sRow4, "窗口尺寸：", 76);
        AddSpanLabel(sRow4, "宽：", 34);
        _widthNum = AddNum(sRow4, 72, 0, 4000, 1);
        _widthNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowWidth = (int)_widthNum.Value; _main.ApplyAppearance(); } };
        AddSpanLabel(sRow4, "高：", 34);
        _heightNum = AddNum(sRow4, 72, 0, 4000, 1);
        _heightNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.WindowHeight = (int)_heightNum.Value; _main.ApplyAppearance(); } };
        var resetBtn = new Button { Text = "重置", Width = 52, Height = 26, Margin = new Padding(8, 0, 0, 0) };
        var sizeHint = AddSpanLabel(sRow4, "0=自适应", 80);
        sizeHint.ForeColor = Color.Gray;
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
        sRow4.Controls.Add(resetBtn);

        FinishGroups(typography, surface);
    }

    // 位置页

    private void BuildPosition(TabPage page)
    {
        var body = NewBody(page);
        var g = NewGroupFull(body, "位置");

        var row1 = NewRow(g, RowH);
        AddLabel(row1, "屏幕：", 58);
        _screenCombo = AddCombo(row1, 180);
        var screens = Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
            _screenCombo.Items.Add($"屏幕 {i + 1}  ({screens[i].Bounds.Width}×{screens[i].Bounds.Height})");
        _screenCombo.SelectedIndexChanged += (s, e) => { if (!_loading) _main.ApplyScreen(_screenCombo.SelectedIndex); };
        var tl = AddCornerBtn(row1, "左上");
        tl.Click += (s, e) => _main.ApplyPreset(PositionPreset.TopLeft);
        var tr = AddCornerBtn(row1, "右上");
        tr.Click += (s, e) => _main.ApplyPreset(PositionPreset.TopRight);
        var bl = AddCornerBtn(row1, "左下");
        bl.Click += (s, e) => _main.ApplyPreset(PositionPreset.BottomLeft);
        var br = AddCornerBtn(row1, "右下");
        br.Click += (s, e) => _main.ApplyPreset(PositionPreset.BottomRight);

        var row2 = NewRow(g, RowH);
        AddLabel(row2, "坐标 X：", 90);
        _xNum = AddNum(row2, 96, -32000, 32000, 1);
        AddSpanLabel(row2, "Y：", 32);
        _yNum = AddNum(row2, 96, -32000, 32000, 1);
        var applyBtn = new Button { Text = "应用坐标", Width = 84, Height = 26, Margin = new Padding(8, 0, 0, 0) };
        applyBtn.Click += (s, e) => { if (!_loading) _main.ApplyCustomPosition((int)_xNum.Value, (int)_yNum.Value); };
        row2.Controls.Add(applyBtn);
        var hint2 = AddSpanLabel(row2, "（拖动时钟窗口后自动保存）", 174);
        hint2.ForeColor = Color.Gray;

        var row3 = NewRow(g, RowH);
        AddLabel(row3, "时钟文字：", 94);
        _clockAlignCombo = AddCombo(row3, 124);
        _clockAlignCombo.Items.AddRange(new object[] { "左对齐", "居中", "右对齐" });
        _clockAlignCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.ClockTextAlign = (TextAlignMode)_clockAlignCombo.SelectedIndex;
            ConfigStore.Log("设置变更：时钟文字对齐=" + _clockAlignCombo.Text);
            _main.ApplyDisplayOptions();
        };
        AddSpanLabel(row3, "年月日文字：", 96);
        _dateAlignCombo = AddCombo(row3, 124);
        _dateAlignCombo.Items.AddRange(new object[] { "左对齐", "居中", "右对齐" });
        _dateAlignCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.DateTextAlign = (TextAlignMode)_dateAlignCombo.SelectedIndex;
            ConfigStore.Log("设置变更：年月日文字对齐=" + _dateAlignCombo.Text);
            _main.ApplyDisplayOptions();
        };
        var hint3 = AddSpanLabel(row3, "（以时钟窗口宽度为准）", 150);
        hint3.ForeColor = Color.Gray;

        FinishGroups(g);
    }

    // 扩展页

    /// <summary>Beta 版扩展页：全部为开关/数值/下拉，改动即时保存并生效</summary>
    private void BuildBetaTab(TabPage page)
    {
        var body = NewBody(page);
        var g = NewGroupFull(body, "Beta 扩展");

        var row1 = NewRow(g, 30);
        AddLabel(row1, "显示层级：", 96);
        _betaFullCk = AddCheck(row1, "全屏画面上层");
        _betaFullCk.Checked = _cfg.LayerFullscreen;
        _betaFullCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.LayerFullscreen = _betaFullCk.Checked; ConfigStore.Save(_cfg); _main.ApplyLayerSettings(); } };
        _betaVideoCk = AddCheck(row1, "视频播放上层");
        _betaVideoCk.Checked = _cfg.LayerVideo;
        _betaVideoCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.LayerVideo = _betaVideoCk.Checked; ConfigStore.Save(_cfg); _main.ApplyLayerSettings(); } };
        _betaClassCk = AddCheck(row1, "电子教室上层");
        _betaClassCk.Checked = _cfg.LayerClassroom;
        _betaClassCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.LayerClassroom = _betaClassCk.Checked; ConfigStore.Save(_cfg); _main.ApplyLayerSettings(); } };

        var row2 = NewRow(g, 30);
        _betaAdaptiveCk = AddCheck(row2, "窗口状态自适应");
        _betaAdaptiveCk.Checked = _cfg.AdaptiveWindowState;
        _betaAdaptiveCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.AdaptiveWindowState = _betaAdaptiveCk.Checked; ConfigStore.Save(_cfg); _main.ApplyLayerSettings(); } };

        var row3 = NewRow(g, 30);
        _betaHideCk = AddCheck(row3, "独占全屏遮挡时临时隐藏");
        _betaHideCk.Checked = _cfg.HideInFullscreen;
        _betaHideCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.HideInFullscreen = _betaHideCk.Checked; ConfigStore.Save(_cfg); _main.ApplyLayerSettings(); } };

        FinishGroups(g);
    }

    // 功能页

    private void BuildFunctions(TabPage page)
    {
        var body = NewBody(page);
        var cols = NewColumns(body, 2);
        var interaction = NewGroup(cols, 0, "交互与显示");
        var clock = NewGroup(cols, 1, "时间与校准");

        // 交互与显示
        var iRow1 = NewRow(interaction, RowH);
        _topCk = AddCheck(iRow1, "始终置顶");
        _topCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyTopmost(_topCk.Checked); };
        _secCk = AddCheck(iRow1, "显示秒数");
        _secCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplySeconds(_secCk.Checked); };

        var iRow2 = NewRow(interaction, RowH);
        _pierceCk = AddCheck(iRow2, "鼠标穿透");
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
        _avoidCk = AddCheck(iRow2, "鼠标躲避");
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
        AddLabel(iRow2, "块大小：", 76);
        _avoidSizeNum = AddNum(iRow2, 62, AppConfig.TileSizeMin, AppConfig.TileSizeMax, 1);
        _avoidSizeNum.Enabled = _cfg.MouseAvoidance;
        _avoidSizeNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.MouseAvoidanceTileSize = (int)_avoidSizeNum.Value; ConfigStore.Save(_cfg); } };

        var iRow3 = NewRow(interaction, RowH);
        AddLabel(iRow3, "优先角落：", 92);
        _betaCornerCombo = AddCombo(iRow3, 90);
        _betaCornerCombo.Items.AddRange(new object[] { "右上", "左上", "右下", "左下" });
        _betaCornerCombo.SelectedIndex = JsonMini.Clamp((int)_cfg.AvoidCornerMode, 0, Math.Max(0, _betaCornerCombo.Items.Count - 1));
        _betaCornerCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.AvoidCornerMode = (AvoidCorner)_betaCornerCombo.SelectedIndex; ConfigStore.Save(_cfg); } };
        AddSpanLabel(iRow3, "偏移：", 56);
        _betaAvoidOffsetNum = AddNum(iRow3, 58, 0, 240, 1);
        _betaAvoidOffsetNum.Value = JsonMini.Clamp(_cfg.AvoidOffset, 0, 240);
        _betaAvoidOffsetNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.AvoidOffset = (int)_betaAvoidOffsetNum.Value; ConfigStore.Save(_cfg); } };

        var iRow4 = NewRow(interaction, RowH);
        _autostartCk = AddCheck(iRow4, "开机自启");
        _autostartCk.CheckedChanged += (s, e) => { if (!_loading) _main.ApplyAutoStart(_autostartCk.Checked); };
        AddLabel(iRow4, "躲避延迟：", 88);
        _avoidDelayNum = AddNum(iRow4, 58, AppConfig.AvoidDelayMin, AppConfig.AvoidDelayMax, 1);
        _avoidDelayNum.ValueChanged += (s, e) => { if (!_loading) { _cfg.MouseAvoidanceDelaySeconds = (int)_avoidDelayNum.Value; ConfigStore.Save(_cfg); } };

        var iRow5 = NewRow(interaction, RowH);
        _multipleCk = AddCheck(iRow5, "允许存在多个进程");
        _multipleCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.AllowMultipleInstances = _multipleCk.Checked; ConfigStore.Save(_cfg); } };

        var iRow6 = NewRow(interaction, RowH);
        // OLED 防烧屏：LCD 无需开启，默认关闭
        _shiftCk = AddCheck(iRow6, "OLED 防烧屏偏移");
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
        AddLabel(iRow6, "幅度±：", 66);
        _shiftAmpNum = AddNum(iRow6, 44, 1, 2, 1);
        _shiftAmpNum.Enabled = _cfg.PixelShiftEnabled;
        _shiftAmpNum.ValueChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.PixelShiftAmplitude = (int)_shiftAmpNum.Value;
            ConfigStore.Save(_cfg);
            _main.ApplyPixelShiftSettings();
        };
        AddLabel(iRow6, "周期(s)：", 70);
        _shiftPeriodNum = AddNum(iRow6, 56, 20, 300, 1);
        _shiftPeriodNum.Enabled = _cfg.PixelShiftEnabled;
        _shiftPeriodNum.ValueChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.PixelShiftIntervalSeconds = (int)_shiftPeriodNum.Value;
            ConfigStore.Save(_cfg);
            _main.ApplyPixelShiftSettings();
        };

        // 时间与校准
        var cRow1 = NewRow(clock, RowH);
        AddLabel(cRow1, "时间制式：", 96);
        _hourCombo = AddCombo(cRow1, 140);
        _hourCombo.Items.AddRange(new object[] { "24 小时制", "12 小时制" });
        _hourCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            bool use24 = _hourCombo.SelectedIndex == 0;
            // 24 小时制下 AM/PM 无意义：置灰但保留用户在上次 12 小时制时的选择
            _ampmCk.Enabled = !use24;
            _main.Apply24Hour(use24);
        };
        _ampmCk = AddCheck(cRow1, "显示 AM / PM");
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

        var cRow2 = NewRow(clock, RowH);
        _dateCk = AddCheck(cRow2, "显示年月日");
        _dateCk.CheckedChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.ShowDate = _dateCk.Checked;
            _dateOptionsPanel.Visible = _dateCk.Checked;
            ConfigStore.Log("设置变更：显示年月日=" + _cfg.ShowDate);
            _main.ApplyDisplayOptions();
        };
        _dateOptionsPanel = new Panel { Visible = false, Size = new Size(340, 28), Margin = new Padding(0) };
        var dateInner = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0) };
        AddSpanLabel(dateInner, "位置：", 40);
        var datePosCombo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 88, Margin = new Padding(0, 0, 4, 0) };
        datePosCombo.Items.AddRange(new object[] { "左侧", "右侧", "上侧", "下侧" });
        datePosCombo.SelectedIndexChanged += (s, e) => { if (!_loading) { _cfg.DatePosition = (DatePosition)datePosCombo.SelectedIndex; ConfigStore.Save(_cfg); _main.ApplyDisplayOptions(); } };
        dateInner.Controls.Add(datePosCombo);
        _yearCk = AddCheck(dateInner, "年");
        _monthCk = AddCheck(dateInner, "月");
        _dayCk = AddCheck(dateInner, "日");
        _weekCk = AddCheck(dateInner, "星期");
        _yearCk.CheckedChanged += (s, e) => UpdateDateParts();
        _monthCk.CheckedChanged += (s, e) => UpdateDateParts();
        _dayCk.CheckedChanged += (s, e) => UpdateDateParts();
        _weekCk.CheckedChanged += (s, e) => UpdateDateParts();
        _dateOptionsPanel.Controls.Add(dateInner);
        cRow2.Controls.Add(_dateOptionsPanel);

        var cRow3 = NewRow(clock, RowH);
        _offscreenCk = AddCheck(cRow3, "允许时钟部分文字超出屏幕");
        _offscreenCk.CheckedChanged += (s, e) => { if (!_loading) { _cfg.AllowOffscreenText = _offscreenCk.Checked; _main.ApplyDisplayOptions(); } };

        var cRow4 = NewRow(clock, RowH);
        AddLabel(cRow4, "时间校准：", 88);
        _calibrationCombo = AddCombo(cRow4, 156);
        _calibrationCombo.Items.AddRange(new object[] { "以系统时间为准", "默认校准服务器", "自定义校准服务器" });
        _calibrationCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _cfg.TimeCalibration = (TimeCalibrationMode)_calibrationCombo.SelectedIndex;
            _serverText.Enabled = _calibrationCombo.SelectedIndex == 2;
            _main.ApplyCalibrationSettings();
        };
        _serverText = new TextBox { Width = 160, Text = _cfg.TimeServer, Margin = new Padding(0, 0, 8, 0) };
        _serverText.TextChanged += (s, e) => { if (!_loading) { _cfg.TimeServer = _serverText.Text.Trim(); ConfigStore.Save(_cfg); } };
        _serverText.Leave += (s, e) => { if (!_loading && _cfg.TimeCalibration == TimeCalibrationMode.CustomServer) _main.ApplyCalibrationSettings(); };
        cRow4.Controls.Add(_serverText);

        var cRow5 = NewRow(clock, RowH);
        _calibrationStatusLbl = new Label
        {
            Text = "校准状态：--", AutoSize = false, AutoEllipsis = true, Width = 430, Height = 20,
            ForeColor = Color.Gray,
        };
        cRow5.Controls.Add(_calibrationStatusLbl);

        FinishGroups(interaction, clock);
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

    // 主题

    /// <summary>按当前配置主题重绘整个设置面板</summary>
    private void ApplyTheme()
    {
        UiTheme.Apply(this, UiTheme.Resolve(_cfg.ThemeMode));
    }

    // 布局容器与控件工厂

    private Panel NewBody(TabPage page)
    {
        // 用 Panel 承接分组：Panel 会把 Dock=Top 的子表拉伸到整宽
        var body = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(10, 8, 10, 10),
            Margin = new Padding(0),
        };
        page.Controls.Add(body);
        DisableHorizontalScroll(body);
        return body;
    }

    private TableLayoutPanel NewColumns(Panel body, int columns)
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = columns,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            AutoSize = false,
        };
        for (int i = 0; i < columns; i++)
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        // 行高按分组内容自适应
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.Controls.Add(t);
        return t;
    }

    private GroupBox NewGroup(TableLayoutPanel t, int col, string title)
    {
        var g = new GroupBox { Text = title, Dock = DockStyle.Top, Margin = new Padding(0, 0, 10, 0) };
        var content = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(16, 26, 16, 8),
            Margin = new Padding(0),
        };
        g.Controls.Add(content);
        _groupContent[g] = content;
        _groupRowHeights[g] = new System.Collections.Generic.List<int>();
        t.Controls.Add(g, col, 0);
        return g;
    }

    private GroupBox NewGroupFull(Panel body, string title)
    {
        var t = NewColumns(body, 1);
        return NewGroup(t, 0, title);
    }

    private FlowLayoutPanel NewRow(GroupBox g, int height)
    {
        var content = _groupContent[g];
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Height = height,
            MinimumSize = new Size(0, height),
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 1, 0, 2),
        };
        content.Controls.Add(row);
        _groupRowHeights[g].Add(height + row.Margin.Top + row.Margin.Bottom);
        return row;
    }

    /// <summary>按各组实际行数计算分组高度，并把同排分组等高</summary>
    private void FinishGroups(params GroupBox[] groups)
    {
        int max = 0;
        foreach (var g in groups)
        {
            var content = _groupContent[g];
            int h = content.Padding.Top + content.Padding.Bottom + 6;
            foreach (int rh in _groupRowHeights[g]) h += rh;
            if (h > max) max = h;
        }
        foreach (var g in groups) g.Height = max;
        // GroupBox 不参与 AutoSize 传播…
        foreach (var g in groups)
        {
            if (g.Parent is TableLayoutPanel t) t.Height = max;
        }
    }

    /// <summary>行内垂直居中：FlowLayoutPanel 默认把控件顶到行首…</summary>
    private void CenterRows()
    {
        foreach (var kv in _groupContent)
        {
            foreach (Control c in kv.Value.Controls)
            {
                if (c is not FlowLayoutPanel row) continue;
                foreach (Control k in row.Controls)
                {
                    int top = Math.Max(0, (row.Height - k.Height) / 2);
                    k.Margin = new Padding(k.Margin.Left, top, k.Margin.Right, 0);
                }
                row.PerformLayout();
            }
        }
    }

    /// <summary>按内容实际高度校正分组框：FinishGroups 只按行高估算…</summary>
    private void FitGroupHeights()
    {
        foreach (var grp in _groupContent.Keys.Where(x => x.Parent is TableLayoutPanel).GroupBy(x => x.Parent))
        {
            int need = 0;
            foreach (var g in grp) need = Math.Max(need, _groupContent[g].Bottom + 8);
            foreach (var g in grp) g.Height = need;
            if (grp.Key is TableLayoutPanel t) t.Height = need;
        }
        foreach (var kv in _groupContent)
            if (kv.Value.Bottom + 8 > kv.Key.Height) kv.Key.Height = kv.Value.Bottom + 8;
    }

    /// <summary>当前 DPI 相对 96 DPI 的缩放比；布局常量必须一起缩放，否则高 DPI 下窗口高度会被算小</summary>
    private float UiScale()
    {
        SizeF current = CurrentAutoScaleDimensions;
        if (current.Width <= 0) return 1f;
        return current.Width / 96f;
    }

    private int Scaled(int px) => (int)Math.Round(px * UiScale());

    /// <summary>单组页面（位置/扩展）内容很少时会变成「一张小卡片漂在空白页里」…</summary>
    private void FitWindowToContent()
    {
        if (_tabs == null || _tabs.TabPages.Count == 0) return;
        int need = 0;
        foreach (TabPage page in _tabs.TabPages)
            need = Math.Max(need, MeasurePageHeight(page));
        if (need <= 0) return;
        int tabH = need + Scaled(28);
        int totalH = tabH + Scaled(48) + Scaled(12);
        if (Math.Abs(ClientSize.Height - totalH) > 2)
            ClientSize = new Size(ClientSize.Width, totalH);
        MinimumSize = new Size(Scaled(1096), totalH + Scaled(40));
    }

    /// <summary>按页面实际内容测量高度；Dock=Fill 的表格/日志框不能拿自身高度反推内容高度</summary>
    private int MeasurePageHeight(TabPage page)
    {
        if (page.Text == "时钟" || page.Text == "日志") return Scaled(288);
        var body = page.Controls.OfType<Panel>().FirstOrDefault(
            p => p.Dock == DockStyle.Fill && p.Controls.OfType<TableLayoutPanel>().Any());
        if (body != null)
        {
            int extra = Scaled(4);
            int total = body.Padding.Top + body.Padding.Bottom + extra;
            foreach (TableLayoutPanel tlp in body.Controls.OfType<TableLayoutPanel>())
            {
                int groupMax = 0;
                foreach (GroupBox g in tlp.Controls.OfType<GroupBox>())
                {
                    int gh = g.Height;
                    if (_groupContent.TryGetValue(g, out FlowLayoutPanel? content))
                        gh = Math.Max(gh, content.Bottom + Scaled(8));
                    groupMax = Math.Max(groupMax, gh);
                }
                total += Math.Max(groupMax, tlp.Height) + tlp.Margin.Top + tlp.Margin.Bottom;
            }
            return total + extra;
        }
        int bottom = 0;
        foreach (Control c in page.Controls)
            if (c.Visible) bottom = Math.Max(bottom, c.Bottom);
        return Math.Max(Scaled(48), bottom + Scaled(8));
    }

    private void StretchGroupsToPage()
    {
        if (_tabs == null) return;
        foreach (TabPage page in _tabs.TabPages)
        {
            int target = page.ClientSize.Height - 8;
            foreach (Control body in page.Controls)
            {
                if (body is not Panel p) continue;
                foreach (Control t in p.Controls)
                {
                    if (t is not TableLayoutPanel tlp) continue;
                    // 需要高度按「内容实际底边」算，不能用当前组框高度（已拉伸过，会越拉越大）
                    int need = 0;
                    foreach (Control g in tlp.Controls)
                        need = Math.Max(need, g is GroupBox gb && _groupContent.TryGetValue(gb, out var c) ? c.Bottom + 8 : g.Height);
                    int h = Math.Max(need, target);
                    tlp.Height = h;
                    foreach (Control g in tlp.Controls) g.Height = h;
                }
            }
        }
    }

    /// <summary>关闭页内多余的横向滚动条（纵向滚动保留）</summary>
    private static void DisableHorizontalScroll(Control c)
    {
        var prop = typeof(ScrollableControl).GetProperty("HScroll",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (prop != null && prop.CanWrite) prop.SetValue(c, false, null);
    }

    /// <summary>标签随当前字体/DPI 自动量宽；MinimumSize 只负责保持 96 DPI 设计基准下的列对齐</summary>
    private Label AddLabel(FlowLayoutPanel row, string text, int labelWidth)
    {
        var l = new Label
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(Scaled(labelWidth), 0),
            TextAlign = ContentAlignment.MiddleRight,
            Margin = new Padding(0, 0, 8, 0),
        };
        row.Controls.Add(l);
        return l;
    }

    private Label AddSpanLabel(FlowLayoutPanel row, string text, int width)
    {
        var l = new Label
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(Scaled(width), 0),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(8, 0, 0, 0),
        };
        row.Controls.Add(l);
        return l;
    }

    private static ComboBox AddCombo(FlowLayoutPanel row, int width)
    {
        var c = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, Margin = new Padding(0, 0, 8, 0) };
        row.Controls.Add(c);
        return c;
    }

    private static NumericUpDown AddNum(FlowLayoutPanel row, int width, int min, int max, int inc)
    {
        var n = new NumericUpDown
        {
            Width = width,
            Minimum = min,
            Maximum = max,
            Increment = inc,
            ThousandsSeparator = false,
            Margin = new Padding(0, 0, 8, 0),
        };
        row.Controls.Add(n);
        return n;
    }

    private static Button AddColorBtn(FlowLayoutPanel row, int width)
    {
        var b = new Button { Width = width, Height = 26, FlatStyle = FlatStyle.Flat, Tag = "swatch", Margin = new Padding(0, 0, 8, 0) };
        b.FlatAppearance.BorderColor = Color.Gray;
        row.Controls.Add(b);
        return b;
    }

    private static TrackBar AddTrack(FlowLayoutPanel row, int width, int min, int max)
    {
        var t = new TrackBar
        {
            Width = width,
            Height = 45,
            Minimum = min,
            Maximum = max,
            TickStyle = TickStyle.None,
            SmallChange = 1,
            LargeChange = 5,
            Margin = new Padding(0, 0, 8, 0),
        };
        row.Controls.Add(t);
        return t;
    }

    private static CheckBox AddCheck(FlowLayoutPanel row, string text)
    {
        var c = new CheckBox { Text = text, AutoSize = true, Margin = new Padding(0, 0, 12, 0) };
        row.Controls.Add(c);
        return c;
    }

    private static Button AddCornerBtn(FlowLayoutPanel row, string text)
    {
        var b = new Button { Text = text, Width = 60, Height = 28, Margin = new Padding(0, 0, 8, 0) };
        row.Controls.Add(b);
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
        _main.ApplyLayerSettings();
        RefreshFromConfig();
        ApplyTheme();
    }

    /// <summary>回填 Beta 扩展页控件（_loading 保护下调用，避免把回填当成用户修改写盘）</summary>
    private void RefreshBetaTab()
    {
        if (_betaFullCk == null) return;
        _betaFullCk.Checked = _cfg.LayerFullscreen;
        _betaVideoCk.Checked = _cfg.LayerVideo;
        _betaClassCk.Checked = _cfg.LayerClassroom;
        _betaAdaptiveCk.Checked = _cfg.AdaptiveWindowState;
        _betaCornerCombo.SelectedIndex = JsonMini.Clamp((int)_cfg.AvoidCornerMode, 0, Math.Max(0, _betaCornerCombo.Items.Count - 1));
        _betaAvoidOffsetNum.Value = JsonMini.Clamp(_cfg.AvoidOffset, 0, 240);
        _betaHideCk.Checked = _cfg.HideInFullscreen;
        _betaWrapCk.Checked = _cfg.WrapText;
        _betaBgWNum.Value = JsonMini.Clamp(_cfg.PlainBgWidth, 0, 3000);
        _betaBgHNum.Value = JsonMini.Clamp(_cfg.PlainBgHeight, 0, 3000);
    }

    // 配置同步

    /// <summary>从配置刷新控件显示（命令行/外部修改时同步），_loading 防回环</summary>
    public void RefreshFromConfig()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            _themeCombo.SelectedIndex = JsonMini.Clamp(_cfg.ThemeMode, 0, 2);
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
            if (_dateOptionsPanel.Controls.OfType<FlowLayoutPanel>().FirstOrDefault() is FlowLayoutPanel dateInner &&
                dateInner.Controls.OfType<ComboBox>().FirstOrDefault() is ComboBox datePosCombo)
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
            RefreshBetaTab();
        }
        finally
        {
            _loading = false;
        }
        SyncPosDisplay();
    }

    private void SyncPosDisplay()
    {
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
