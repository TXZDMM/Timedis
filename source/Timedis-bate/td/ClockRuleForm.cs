using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Timedis;

/// <summary>新增或编辑定时提醒（含每条提醒独立的动效与命令设置）</summary>
internal sealed class ClockRuleForm : Form
{
    private readonly ClockRule _rule;
    private readonly ComboBox _day = new ThemedComboBox();
    private readonly DateTimePicker _date = new();
    private readonly NumericUpDown _hour = new();
    private readonly NumericUpDown _minute = new();
    private readonly Label _timePreview = new();
    private readonly TextBox _text = new();
    private readonly ComboBox _seconds = new ThemedComboBox();
    private readonly NumericUpDown _customSeconds = new();
    private readonly ComboBox _repeat = new ThemedComboBox();
    private readonly ComboBox _sound = new ThemedComboBox();

    // 提醒动效（每条提醒独立）
    private readonly CheckBox _repeatCk = new();
    private readonly NumericUpDown _repeatNum = new();
    private readonly CheckBox _charCk = new();
    private readonly NumericUpDown _charNum = new();
    private readonly CheckBox _bannerCk = new();
    private readonly ComboBox _bannerDir = new ThemedComboBox();
    private readonly NumericUpDown _bannerSpeed = new();
    private readonly ComboBox _noticeDir = new ThemedComboBox();
    private readonly TextBox _soundFile = new();
    private readonly CheckBox _cmdCk = new();
    private readonly TextBox _cmdText = new();
    private readonly CheckBox _cmdAdmin = new();

    public ClockRuleForm(ClockRule? rule = null, int themeMode = 0)
    {
        _rule = rule == null ? new ClockRule() : new ClockRule
        {
            DayMode = rule.DayMode, SpecificDate = rule.SpecificDate, TimeMinutes = rule.TimeMinutes,
            Text = rule.Text, DisplaySeconds = rule.DisplaySeconds,
            RepeatMode = rule.RepeatMode, EnabledRepeatMode = rule.EnabledRepeatMode,
            PlaySound = rule.PlaySound, LastTriggeredDate = rule.LastTriggeredDate,
            RepeatNotice = rule.RepeatNotice, RepeatNoticeIntervalSeconds = rule.RepeatNoticeIntervalSeconds,
            CharByChar = rule.CharByChar, CharStepMs = rule.CharStepMs,
            BannerScroll = rule.BannerScroll, BannerRightToLeft = rule.BannerRightToLeft,
            BannerSpeedMs = rule.BannerSpeedMs, NoticeDir = rule.NoticeDir,
            CustomSoundFile = rule.CustomSoundFile, CmdAfterNotice = rule.CmdAfterNotice,
            CmdText = rule.CmdText, CmdAsAdmin = rule.CmdAsAdmin,
        };
        Text = rule == null ? "新增时钟" : "修改时钟";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        TopMost = true;
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(460, 660);
        Font = new Font("Microsoft YaHei UI", 9f);
        BuildUi();
        LoadRule();
        UiTheme.Apply(this, UiTheme.Resolve(themeMode));
    }

    public ClockRule Rule => _rule;

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(16, 14, 16, 10),
            Margin = new Padding(0),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
        Controls.Add(root);

        // 外层两列表格：上半主区行流，下半动效分组
        var bodyLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(2),
            Margin = new Padding(0),
        };
        bodyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bodyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        bodyLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(bodyLayout, 0, 0);
        var mainTable = new TableLayoutPanel
        {
            // 不能用 AutoSize：AutoSize 与 RowCount++ /…
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 0,
            AutoSize = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bodyLayout.Controls.Add(mainTable, 0, 0);

        // 天
        var rowDay = NewRow(mainTable, 30);
        AddLabel(rowDay, "天：", 86);
        _day.SetBounds(0, 0, 320, 26);
        _day.DropDownStyle = ComboBoxStyle.DropDownList;
        _day.Items.AddRange(new object[] { "每天", "工作日", "具体日期" });
        _day.SelectedIndexChanged += (s, e) => _date.Enabled = _day.SelectedIndex == 2;
        rowDay.Controls.Add(_day);

        // 日期
        var rowDate = NewRow(mainTable, 30);
        AddLabel(rowDate, "日期：", 86);
        _date.Format = DateTimePickerFormat.Short;
        _date.SetBounds(0, 0, 320, 26);
        rowDate.Controls.Add(_date);

        // 时间
        var rowTime = NewRow(mainTable, 30);
        AddLabel(rowTime, "时间：", 86);
        _hour.SetBounds(0, 0, 52, 26); _hour.Minimum = 0; _hour.Maximum = 23; _hour.Increment = 1; rowTime.Controls.Add(_hour);
        AddSpanLabel(rowTime, "时", 24);
        _minute.SetBounds(0, 0, 52, 26); _minute.Minimum = 0; _minute.Maximum = 59; _minute.Increment = 1; rowTime.Controls.Add(_minute);
        AddSpanLabel(rowTime, "分", 24);
        var hint = new Label { Text = "（0-23 时）", AutoSize = true, ForeColor = Color.Gray, Margin = new Padding(8, 0, 0, 0) };
        rowTime.Controls.Add(hint);
        _hour.ValueChanged += (s, e) => UpdateTimePreview();
        _minute.ValueChanged += (s, e) => UpdateTimePreview();

        _timePreview.SetBounds(0, 0, 320, 18); _timePreview.ForeColor = Color.Gray; _timePreview.AutoSize = true;
        var tpRow = NewRow(mainTable, 18);
        tpRow.Controls.Add(_timePreview);

        // 文本
        var rowText = NewRow(mainTable, 30);
        AddLabel(rowText, "文本：", 86);
        _text.SetBounds(0, 0, 320, 26);
        _text.MaxLength = 32767;
        _text.TextChanged += (s, e) => UpdateCount();
        rowText.Controls.Add(_text);

        // 显示秒数
        var rowSeconds = NewRow(mainTable, 30);
        AddLabel(rowSeconds, "显示秒数：", 86);
        _seconds.DropDownStyle = ComboBoxStyle.DropDownList;
        _seconds.SetBounds(0, 0, 130, 26);
        _seconds.Items.AddRange(new object[] { "2 秒", "5 秒", "10 秒", "自定义" });
        _seconds.SelectedIndexChanged += (s, e) =>
        {
            _customSeconds.Enabled = _seconds.SelectedIndex == 3;
            UiTheme.Restyle(_customSeconds);
        };
        rowSeconds.Controls.Add(_seconds);
        _customSeconds.SetBounds(0, 0, 70, 26); _customSeconds.Minimum = 1; _customSeconds.Maximum = 3600; _customSeconds.Increment = 1;
        rowSeconds.Controls.Add(_customSeconds);

        // 启用
        var rowRepeat = NewRow(mainTable, 30);
        AddLabel(rowRepeat, "启用：", 86);
        _repeat.DropDownStyle = ComboBoxStyle.DropDownList;
        _repeat.SetBounds(0, 0, 150, 26);
        _repeat.Items.AddRange(new object[] { "重复", "仅一次", "禁用" });
        rowRepeat.Controls.Add(_repeat);

        // 声音
        var rowSound = NewRow(mainTable, 30);
        AddLabel(rowSound, "声音：", 86);
        _sound.DropDownStyle = ComboBoxStyle.DropDownList;
        _sound.SetBounds(0, 0, 150, 26);
        _sound.Items.AddRange(new object[] { "系统提示音", "无声音" });
        rowSound.Controls.Add(_sound);

        // 提醒动效
        var effectGroup = new GroupBox { Text = "提醒动效与提示", Dock = DockStyle.Top, Margin = new Padding(0, 6, 0, 0) };
        var effectTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 0,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(14, 26, 14, 10),
            Margin = new Padding(0),
        };
        effectTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        effectGroup.Controls.Add(effectTable);
        bodyLayout.Controls.Add(effectGroup, 0, 1);

        // 循环拉出收回
        var eRow1 = NewRow(effectTable, 32);
        _repeatCk.Text = "循环拉出收回";
        _repeatCk.AutoSize = true;
        _repeatCk.CheckedChanged += (s, e) => { _repeatNum.Enabled = _repeatCk.Checked; UiTheme.Restyle(_repeatNum); };
        eRow1.Controls.Add(_repeatCk);
        AddSpanLabel(eRow1, "间隔(s)：", 74);
        _repeatNum.SetBounds(0, 0, 60, 26);
        _repeatNum.Minimum = 1; _repeatNum.Maximum = 3600; _repeatNum.Increment = 1;
        eRow1.Controls.Add(_repeatNum);

        // 逐字拉出
        var eRow2 = NewRow(effectTable, 32);
        _charCk.Text = "逐字拉出";
        _charCk.AutoSize = true;
        _charCk.CheckedChanged += (s, e) => { _charNum.Enabled = _charCk.Checked; UiTheme.Restyle(_charNum); };
        eRow2.Controls.Add(_charCk);
        AddSpanLabel(eRow2, "单字(ms)：", 86);
        _charNum.SetBounds(0, 0, 60, 26);
        _charNum.Minimum = 20; _charNum.Maximum = 1000; _charNum.Increment = 1;
        eRow2.Controls.Add(_charNum);

        // 独立横幅滚动
        var eRow3 = NewRow(effectTable, 32);
        _bannerCk.Text = "独立横幅滚动";
        _bannerCk.AutoSize = true;
        _bannerCk.CheckedChanged += (s, e) =>
        {
            _bannerDir.Enabled = _bannerCk.Checked; _bannerSpeed.Enabled = _bannerCk.Checked;
            UiTheme.Restyle(_bannerDir); UiTheme.Restyle(_bannerSpeed);
        };
        eRow3.Controls.Add(_bannerCk);
        AddSpanLabel(eRow3, "方向：", 48);
        _bannerDir.DropDownStyle = ComboBoxStyle.DropDownList;
        _bannerDir.SetBounds(0, 0, 76, 26);
        _bannerDir.Items.AddRange(new object[] { "从右向左", "从左向右" });
        eRow3.Controls.Add(_bannerDir);
        AddSpanLabel(eRow3, "速度：", 56);
        _bannerSpeed.SetBounds(0, 0, 50, 26);
        _bannerSpeed.Minimum = 16; _bannerSpeed.Maximum = 500; _bannerSpeed.Increment = 1;
        eRow3.Controls.Add(_bannerSpeed);

        // 拉出方向
        var eRow4 = NewRow(effectTable, 32);
        AddLabel(eRow4, "拉出方向：", 96);
        _noticeDir.DropDownStyle = ComboBoxStyle.DropDownList;
        _noticeDir.SetBounds(0, 0, 120, 26);
        _noticeDir.Items.AddRange(new object[] { "左右侧边", "向上", "向下" });
        eRow4.Controls.Add(_noticeDir);

        // 自定义提示音
        var eRow5 = NewRow(effectTable, 32);
        AddLabel(eRow5, "自定义提示音：", 120);
        _soundFile.SetBounds(0, 0, 240, 26);
        eRow5.Controls.Add(_soundFile);
        var soundHintRow = NewRow(effectTable, 22);
        var soundHint = new Label { Text = "（放在 userdata 文件夹里，例如 bell.wav）", AutoSize = true, ForeColor = Color.Gray, Margin = new Padding(128, 0, 0, 0) };
        soundHintRow.Controls.Add(soundHint);

        // 提醒后执行命令
        var eRow6 = NewRow(effectTable, 32);
        _cmdCk.Text = "提醒后执行命令";
        _cmdCk.AutoSize = true;
        _cmdCk.CheckedChanged += (s, e) =>
        {
            _cmdText.Enabled = _cmdCk.Checked; _cmdAdmin.Enabled = _cmdCk.Checked;
            UiTheme.Restyle(_cmdText); UiTheme.Restyle(_cmdAdmin);
        };
        eRow6.Controls.Add(_cmdCk);
        _cmdText.SetBounds(0, 0, 160, 26);
        eRow6.Controls.Add(_cmdText);
        _cmdAdmin.Text = "管理员运行";
        _cmdAdmin.AutoSize = true;
        eRow6.Controls.Add(_cmdAdmin);

        // 行高兜底 + 表格高度显式写死（GroupBox /…
        int rowsHeight = NormalizeRows(mainTable);
        int effectRowsHeight = NormalizeRows(effectTable);

        mainTable.Height = rowsHeight;
        bodyLayout.RowStyles[0] = new RowStyle(SizeType.Absolute, rowsHeight + mainTable.Margin.Vertical);

        // 分组框比表格多 6px 边框带，再加 8px 余量：表格 Dock=Fill…
        int effectHeight = effectTable.Padding.Top + effectTable.Padding.Bottom + 6 + effectRowsHeight + 8;
        effectGroup.Height = effectHeight;
        bodyLayout.RowStyles[1] = new RowStyle(SizeType.Absolute, effectHeight + effectGroup.Margin.Vertical);

        // 内容比客户区高时把窗体撑高，宁可窗口变长也不要让行压在一起
        int needClient = root.Padding.Top + root.Padding.Bottom
                         + (int)bodyLayout.RowStyles[0].Height + (int)bodyLayout.RowStyles[1].Height
                         + 44 + bodyLayout.Padding.Vertical;
        if (needClient > ClientSize.Height) ClientSize = new Size(ClientSize.Width, needClient);

        // 底部按钮栏
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8, 7, 8, 7) };
        var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, Width = 80, Height = 30, Dock = DockStyle.Right };
        ok.Click += (s, e) => { if (!SaveRule()) DialogResult = DialogResult.None; };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Width = 80, Height = 30, Dock = DockStyle.Right };
        footer.Controls.Add(ok);
        footer.Controls.Add(cancel);
        root.Controls.Add(footer, 0, 1);
        AcceptButton = ok; CancelButton = cancel;
    }

    /// <summary>按行内控件回填行高、行内纵向居中，重写行样式，返回表格内容总高</summary>
    private static int NormalizeRows(TableLayoutPanel table)
    {
        int total = 0;
        int index = 0;
        foreach (Control c in table.Controls)
        {
            if (c is FlowLayoutPanel row)
            {
                int need = 0;
                foreach (Control ch in row.Controls) need = Math.Max(need, ch.Height);
                if (need > row.Height) row.Height = need;
                foreach (Control ch in row.Controls)
                {
                    int pad = Math.Max(0, (row.Height - ch.Height) / 2);
                    if (ch.Margin.Top != pad) ch.Margin = new Padding(ch.Margin.Left, pad, ch.Margin.Right, 0);
                }
                total += row.Height + row.Margin.Top + row.Margin.Bottom;
                while (table.RowStyles.Count <= index) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 0f));
                table.RowStyles[index] = new RowStyle(SizeType.Absolute, row.Height + row.Margin.Top + row.Margin.Bottom);
            }
            index++;
        }
        return total;
    }

    private static FlowLayoutPanel NewRow(TableLayoutPanel table, int height)
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Height = height,
            AutoSize = false,
            Margin = new Padding(0, 2, 0, 4),
        };
        int index = table.RowCount;
        table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(row, 0, index);
        return row;
    }

    private static Label AddLabel(FlowLayoutPanel row, string text, int labelWidth)
    {
        var l = new Label
        {
            Text = text,
            AutoSize = false,
            Width = labelWidth,
            TextAlign = ContentAlignment.MiddleRight,
            Margin = new Padding(0, 0, 8, 0),
        };
        row.Controls.Add(l);
        return l;
    }

    private static Label AddSpanLabel(FlowLayoutPanel row, string text, int width)
    {
        var l = new Label
        {
            Text = text,
            AutoSize = false,
            Width = width,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(8, 0, 0, 0),
        };
        row.Controls.Add(l);
        return l;
    }

    private void LoadRule()
    {
        _day.SelectedIndex = (int)_rule.DayMode;
        _date.Enabled = _day.SelectedIndex == 2;
        _date.Value = _rule.SpecificDate < DateTimePicker.MinimumDateTime || _rule.SpecificDate > DateTimePicker.MaximumDateTime
            ? DateTime.Today : _rule.SpecificDate;
        int total = JsonMini.Clamp(_rule.TimeMinutes, 0, 1439);
        _hour.Value = total / 60;
        _minute.Value = total % 60;
        _text.Text = _rule.Text;
        _seconds.SelectedIndex = _rule.DisplaySeconds == 2 ? 0 : _rule.DisplaySeconds == 5 ? 1 : _rule.DisplaySeconds == 10 ? 2 : 3;
        _customSeconds.Value = JsonMini.Clamp(_rule.DisplaySeconds, 1, 3600);
        _customSeconds.Enabled = _seconds.SelectedIndex == 3;
        UiTheme.Restyle(_customSeconds);
        _repeat.SelectedIndex = (int)_rule.RepeatMode;
        _sound.SelectedIndex = _rule.PlaySound ? 0 : 1;

        // 动效回填
        _repeatCk.Checked = _rule.RepeatNotice;
        _repeatNum.Value = JsonMini.Clamp(_rule.RepeatNoticeIntervalSeconds, 1, 3600);
        _repeatNum.Enabled = _rule.RepeatNotice;
        _charCk.Checked = _rule.CharByChar;
        _charNum.Value = JsonMini.Clamp(_rule.CharStepMs, 20, 1000);
        _charNum.Enabled = _rule.CharByChar;
        _bannerCk.Checked = _rule.BannerScroll;
        _bannerDir.SelectedIndex = _rule.BannerRightToLeft ? 0 : 1;
        _bannerDir.Enabled = _rule.BannerScroll;
        _bannerSpeed.Value = JsonMini.Clamp(_rule.BannerSpeedMs, 16, 500);
        _bannerSpeed.Enabled = _rule.BannerScroll;
        _noticeDir.SelectedIndex = (int)_rule.NoticeDir;
        _soundFile.Text = _rule.CustomSoundFile;
        _cmdCk.Checked = _rule.CmdAfterNotice;
        _cmdText.Text = _rule.CmdText;
        _cmdText.Enabled = _rule.CmdAfterNotice;
        _cmdAdmin.Checked = _rule.CmdAsAdmin;
        _cmdAdmin.Enabled = _rule.CmdAfterNotice;
        UpdateCount();
        UpdateTimePreview();
    }

    private void UpdateTimePreview()
    {
        int h = (int)_hour.Value, m = (int)_minute.Value;
        _timePreview.Text = $"将于 {h:00}:{m:00} 提醒（{DayPartLabel(h)} {h}:{m:00}）";
    }

    private static string DayPartLabel(int hour) =>
        hour < 6 ? "凌晨" : hour < 9 ? "早上" : hour < 12 ? "上午" : hour < 13 ? "中午" : hour < 18 ? "下午" : "晚上";

    private void UpdateCount()
    {
    }

    private bool SaveRule()
    {
        if (string.IsNullOrWhiteSpace(_text.Text) || _text.Text.Any(ch => char.IsControl(ch) || char.IsSurrogate(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.PrivateUse))
        {
            MessageBox.Show(this, "文本不能为空；请使用系统支持的常用字符。", "文本无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _text.Focus(); return false;
        }
        _rule.DayMode = (ClockDayMode)_day.SelectedIndex;
        _rule.SpecificDate = _date.Value.Date;
        _rule.TimeMinutes = (int)_hour.Value * 60 + (int)_minute.Value;
        _rule.Text = _text.Text.Trim();
        _rule.DisplaySeconds = _seconds.SelectedIndex switch { 0 => 2, 1 => 5, 2 => 10, _ => Math.Max(1, (int)_customSeconds.Value) };
        _rule.RepeatMode = (ClockRepeatMode)_repeat.SelectedIndex;
        if (_rule.RepeatMode != ClockRepeatMode.Disabled) _rule.EnabledRepeatMode = _rule.RepeatMode;
        _rule.PlaySound = _sound.SelectedIndex == 0;

        _rule.RepeatNotice = _repeatCk.Checked;
        _rule.RepeatNoticeIntervalSeconds = (int)_repeatNum.Value;
        _rule.CharByChar = _charCk.Checked;
        _rule.CharStepMs = (int)_charNum.Value;
        _rule.BannerScroll = _bannerCk.Checked;
        _rule.BannerRightToLeft = _bannerDir.SelectedIndex == 0;
        _rule.BannerSpeedMs = (int)_bannerSpeed.Value;
        _rule.NoticeDir = (NoticeDirection)_noticeDir.SelectedIndex;
        _rule.CustomSoundFile = _soundFile.Text.Trim();
        _rule.CmdAfterNotice = _cmdCk.Checked;
        _rule.CmdText = _cmdText.Text.Trim();
        _rule.CmdAsAdmin = _cmdAdmin.Checked;
        // 编辑“仅一次”规则即重新生效：清空旧触发记录，避免改完时间/日期后永远不再触发
        if (_rule.RepeatMode == ClockRepeatMode.Once) _rule.LastTriggeredDate = DateTime.MinValue;
        return true;
    }
}
