using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Timedis;

/// <summary>新增或编辑定时提醒</summary>
internal sealed class ClockRuleForm : Form
{
    private readonly ClockRule _rule;
    private readonly ComboBox _day = new();
    private readonly DateTimePicker _date = new();
    private readonly NumericUpDown _hour = new();
    private readonly NumericUpDown _minute = new();
    private readonly Label _timePreview = new();
    private readonly TextBox _text = new();
    private readonly Label _count = new();
    private readonly ComboBox _seconds = new();
    private readonly NumericUpDown _customSeconds = new();
    private readonly ComboBox _repeat = new();
    private readonly ComboBox _sound = new();

    public ClockRuleForm(ClockRule? rule = null)
    {
        _rule = rule == null ? new ClockRule() : new ClockRule
        {
            DayMode = rule.DayMode, SpecificDate = rule.SpecificDate, TimeMinutes = rule.TimeMinutes,
            Text = rule.Text, DisplaySeconds = rule.DisplaySeconds,
            RepeatMode = rule.RepeatMode, EnabledRepeatMode = rule.EnabledRepeatMode,
            PlaySound = rule.PlaySound, LastTriggeredDate = rule.LastTriggeredDate,
        };
        Text = rule == null ? "新增时钟" : "修改时钟";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(390, 404);
        Font = new Font("Microsoft YaHei UI", 9f);
        BuildUi();
        LoadRule();
    }

    public ClockRule Rule => _rule;

    private void BuildUi()
    {
        int y = 16;
        AddLabel("天：", 18, y); _day.SetBounds(100, y - 3, 250, 26);
        _day.Items.AddRange(new object[] { "每天", "工作日", "具体日期" });
        _day.SelectedIndexChanged += (s, e) => _date.Enabled = _day.SelectedIndex == 2;
        Controls.Add(_day); y += 42;
        AddLabel("日期：", 18, y); _date.SetBounds(100, y - 3, 250, 26); _date.Format = DateTimePickerFormat.Short; Controls.Add(_date); y += 42;
        AddLabel("时间：", 18, y);
        _hour.SetBounds(100, y - 3, 52, 26); _hour.Minimum = 0; _hour.Maximum = 23; _hour.Increment = 1; Controls.Add(_hour);
        AddLabel("时", 156, y);
        _minute.SetBounds(180, y - 3, 52, 26); _minute.Minimum = 0; _minute.Maximum = 59; _minute.Increment = 1; Controls.Add(_minute);
        AddLabel("分", 236, y);
        var hint = new Label { Text = "（0-23 时）", AutoSize = true, ForeColor = Color.Gray, Location = new Point(290, y + 3) };
        Controls.Add(hint);
        _hour.ValueChanged += (s, e) => UpdateTimePreview();
        _minute.ValueChanged += (s, e) => UpdateTimePreview();
        y += 26;
        _timePreview.SetBounds(100, y, 260, 18); _timePreview.ForeColor = Color.Gray; _timePreview.AutoSize = true; Controls.Add(_timePreview); y += 34;
        AddLabel("文本：", 18, y); _text.SetBounds(100, y - 3, 250, 26); _text.MaxLength = 32767; _text.TextChanged += (s, e) => UpdateCount(); Controls.Add(_text); y += 34;
        _count.SetBounds(100, y, 250, 20); _count.ForeColor = Color.Gray; Controls.Add(_count); y += 32;
        AddLabel("显示秒数：", 18, y); _seconds.SetBounds(100, y - 3, 120, 26); _seconds.DropDownStyle = ComboBoxStyle.DropDownList;
        _seconds.Items.AddRange(new object[] { "2 秒", "5 秒", "10 秒", "自定义" });
        _seconds.SelectedIndexChanged += (s, e) => _customSeconds.Enabled = _seconds.SelectedIndex == 3;
        Controls.Add(_seconds); _customSeconds.SetBounds(235, y - 2, 70, 26); _customSeconds.Minimum = 1; _customSeconds.Maximum = 3600; _customSeconds.Increment = 1; Controls.Add(_customSeconds); y += 42;
        AddLabel("启用：", 18, y); _repeat.SetBounds(100, y - 3, 150, 26); _repeat.DropDownStyle = ComboBoxStyle.DropDownList;
        _repeat.Items.AddRange(new object[] { "重复", "仅一次", "禁用" }); Controls.Add(_repeat); y += 42;
        AddLabel("声音：", 18, y); _sound.SetBounds(100, y - 3, 150, 26); _sound.DropDownStyle = ComboBoxStyle.DropDownList;
        _sound.Items.AddRange(new object[] { "系统提示音", "无声音" }); Controls.Add(_sound); y += 48;
        var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, Location = new Point(190, y), Size = new Size(78, 30) };
        ok.Click += (s, e) => { if (!SaveRule()) DialogResult = DialogResult.None; };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Location = new Point(272, y), Size = new Size(78, 30) };
        Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
    }

    private void AddLabel(string text, int x, int y) => Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(x, y + 3) });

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
        _repeat.SelectedIndex = (int)_rule.RepeatMode;
        _sound.SelectedIndex = _rule.PlaySound ? 0 : 1;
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
        _count.Text = $"已输入 {_text.Text.Length} 字";
        _count.ForeColor = Color.Gray;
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
        // 编辑“仅一次”规则即重新生效：清空旧触发记录，避免改完时间/日期后永远不再触发
        if (_rule.RepeatMode == ClockRepeatMode.Once) _rule.LastTriggeredDate = DateTime.MinValue;
        return true;
    }
}
