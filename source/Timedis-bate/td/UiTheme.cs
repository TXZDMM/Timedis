using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Timedis;

/// <summary>界面主题：跟随系统 / 浅色 / 深色</summary>
public enum ThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>Win10 扁平风调色板 Token</summary>
public sealed class Palette
{
    public Color Back { get; set; }
    public Color Surface { get; set; }
    public Color Fore { get; set; }
    public Color ForeSoft { get; set; }
    public Color Border { get; set; }
    public Color Accent { get; set; }
    public Color AccentHover { get; set; }
    public bool IsDark { get; set; }

    public static readonly Palette Light = new()
    {
        Back = Color.FromArgb(0xF3, 0xF3, 0xF3),
        Surface = Color.FromArgb(0xFF, 0xFF, 0xFF),
        Fore = Color.FromArgb(0x1B, 0x1B, 0x1B),
        ForeSoft = Color.FromArgb(0x55, 0x55, 0x55),
        Border = Color.FromArgb(0x82, 0x82, 0x82),
        Accent = Color.FromArgb(0x00, 0x78, 0xD7),
        AccentHover = Color.FromArgb(0x1A, 0x86, 0xE0),
        IsDark = false,
    };

    public static readonly Palette Dark = new()
    {
        Back = Color.FromArgb(0x20, 0x20, 0x20),
        Surface = Color.FromArgb(0x2B, 0x2B, 0x2B),
        Fore = Color.FromArgb(0xFF, 0xFF, 0xFF),
        ForeSoft = Color.FromArgb(0xB9, 0xB9, 0xB9),
        Border = Color.FromArgb(0x5E, 0x5E, 0x5E),
        Accent = Color.FromArgb(0x4C, 0xC2, 0xFF),
        AccentHover = Color.FromArgb(0x6F, 0xD0, 0xFF),
        IsDark = true,
    };
}

/// <summary>主题解析与递归上色：只作用于设置面板与规则对话框，时钟小窗保持用户自定义配色</summary>
public static class UiTheme
{
    /// <summary>最近一次套用的调色板，供控件状态切换后局部重绘使用</summary>
    public static Palette Current { get; private set; } = Palette.Light;

    public static Palette Resolve(int mode)
    {
        return mode switch
        {
            (int)ThemeMode.Light => Palette.Light,
            (int)ThemeMode.Dark => Palette.Dark,
            _ => IsSystemDark() ? Palette.Dark : Palette.Light,
        };
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false);
            object? v = key?.GetValue("AppsUseLightTheme");
            if (v is int i) return i == 0;
        }
        catch { /* 读不到就按浅色处理 */ }
        return false;
    }

    /// <summary>递归把整棵控件树套到目标调色板上：先处理子控件，最后按控件类型给自身着色</summary>
    public static void Apply(Control root, Palette p)
    {
        if (root == null) return;
        Current = p;
        foreach (Control c in root.Controls) Apply(c, p);
        StyleControl(root, p);
    }

    /// <summary>控件启用/禁用状态变化后，按当前调色板递归重刷该控件及其子树</summary>
    public static void Restyle(Control c)
    {
        if (c != null) Apply(c, Current);
    }

    private static bool IsSoftColor(Color c)
        => c == Color.Gray || c == Color.Empty || c == Palette.Light.ForeSoft || c == Palette.Dark.ForeSoft;

    private static void StyleControl(Control c, Palette p)
    {
        switch (c)
        {
            case TabControl tc:
                tc.BackColor = p.Surface;
                tc.ForeColor = p.Fore;
                break;
            case GroupBox g:
                g.BackColor = p.Surface;
                g.ForeColor = p.Fore;
                break;
            case TabPage tp:
                tp.BackColor = p.Surface;
                tp.ForeColor = p.Fore;
                break;
            case Panel:
                c.BackColor = Color.Transparent;
                c.ForeColor = p.Fore;
                break;
            case LinkLabel ll:
                ll.BackColor = Color.Transparent;
                ll.ForeColor = p.Fore;
                ll.LinkColor = p.Accent;
                ll.VisitedLinkColor = p.Accent;
                break;
            case Label lb:
                lb.BackColor = Color.Transparent;
                lb.ForeColor = IsSoftColor(lb.ForeColor) ? p.ForeSoft : p.Fore;
                break;
            case ComboBox cb:
                cb.BackColor = cb.Enabled ? p.Surface : p.Back;
                cb.ForeColor = cb.Enabled ? p.Fore : p.ForeSoft;
                cb.FlatStyle = FlatStyle.Flat;
                if (cb is ThemedComboBox tcb) tcb.BorderColor = p.Border;
                break;
            case TextBox tb:
                tb.BackColor = tb.Enabled ? p.Surface : p.Back;
                tb.ForeColor = tb.Enabled ? p.Fore : p.ForeSoft;
                tb.BorderStyle = BorderStyle.FixedSingle;
                break;
            case NumericUpDown n:
                n.BackColor = n.Enabled ? p.Surface : p.Back;
                n.ForeColor = n.Enabled ? p.Fore : p.ForeSoft;
                n.BorderStyle = BorderStyle.FixedSingle;
                n.TextAlign = HorizontalAlignment.Right;
                break;
            case CheckBox ck:
                ck.BackColor = Color.Transparent;
                ck.ForeColor = p.Fore;
                ck.FlatStyle = FlatStyle.Flat;
                ck.Padding = new Padding(0);
                break;
            case RadioButton rb:
                rb.BackColor = Color.Transparent;
                rb.ForeColor = p.Fore;
                rb.FlatStyle = FlatStyle.Flat;
                rb.Padding = new Padding(0);
                break;
            case DateTimePicker dtp:
                dtp.BackColor = dtp.Enabled ? p.Surface : p.Back;
                dtp.ForeColor = dtp.Enabled ? p.Fore : p.ForeSoft;
                break;
            case TrackBar tb:
                tb.BackColor = p.Surface;
                tb.ForeColor = p.Fore;
                break;
            case Button b:
                b.FlatStyle = FlatStyle.Flat;
                if (b.Tag as string != "swatch")
                {
                    b.BackColor = p.Surface;
                    b.ForeColor = p.Fore;
                }
                b.FlatAppearance.BorderColor = p.Border;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.MouseOverBackColor = p.AccentHover;
                b.FlatAppearance.MouseDownBackColor = p.Accent;
                break;
            case DataGridView grid:
                grid.BackgroundColor = p.Surface;
                grid.ForeColor = p.Fore;
                grid.GridColor = p.Border;
                grid.BorderStyle = BorderStyle.FixedSingle;
                grid.DefaultCellStyle.BackColor = p.Surface;
                grid.DefaultCellStyle.ForeColor = p.Fore;
                grid.DefaultCellStyle.SelectionBackColor = p.Accent;
                grid.DefaultCellStyle.SelectionForeColor = Color.White;
                grid.ColumnHeadersDefaultCellStyle.BackColor = p.Surface;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = p.Fore;
                grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = p.Surface;
                grid.EnableHeadersVisualStyles = false;
                break;
            default:
                c.BackColor = p.Back;
                c.ForeColor = p.Fore;
                break;
        }
    }
}

/// <summary>net48 的 ComboBox 不暴露…</summary>
internal sealed class ThemedComboBox : ComboBox
{
    private Color _border = Color.Gray;

    public Color BorderColor
    {
        get => _border;
        set { _border = value; Invalidate(); }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x000F)
        {
            using var g = Graphics.FromHwndInternal(Handle);
            using var pen = new Pen(_border, 1);
            g.DrawRectangle(pen, new Rectangle(0, 0, Width - 1, Height - 1));
        }
    }
}
