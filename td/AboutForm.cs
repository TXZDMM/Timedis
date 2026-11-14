using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Timedis;

/// <summary>
/// 关于对话框：软件信息、署名、使用场景、意见反馈（跳转 52pojie）、
/// 支持 CMD 与可用命令、AI 使用报告。内容以分隔线分区。
/// </summary>
public class AboutForm : Form
{
    private const string VersionText = "v1.0.0";
    private const string Author = "TXZDMM";

    public AboutForm()
    {
        Text = "关于 Timedis";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(470, 640);
        Font = new Font("Microsoft YaHei UI", 9f);
        BackColor = Color.White;
        AutoScroll = true;

        BuildUi();
    }

    private void BuildUi()
    {
        int x = 18;
        int y = 16;
        int w = ClientSize.Width - 36;

        // 标题区
        AddLabel(x, y, w, "Timedis 课堂时钟", 20f, FontStyle.Bold, Color.FromArgb(0, 88, 208));
        y += 38;   // 20f 标题实际高度约 35px，留足间距避免与版本行重叠
        AddLabel(x, y, w, VersionText + " · 作者 " + Author, 9.5f, FontStyle.Regular, Color.Gray);
        y += 22;
        y = AddSeparator(y);

        // 使用场景
        AddLabel(x, y, w, "使用场景：教学班级大屏", 9.5f, FontStyle.Bold, Color.Black);
        y += 20;
        y = AddSeparator(y);

        // 软件介绍
        AddLabel(x, y, w, "一款面向教学 / 课堂投影场景的轻量级桌面时钟：透明悬浮、防误关、" +
                          "命令行控制、全维度外观自定义、四角快捷定位、配置持久化。", 9f, FontStyle.Regular, Color.FromArgb(40, 40, 40));
        y += 46;
        AddLabel(x, y, w, "官网：", 9.5f, FontStyle.Bold, Color.Black);
        var website = new LinkLabel
        {
            Text = "https://txzdmm.github.io/site/",
            Location = new Point(x + 48, y),
            AutoSize = true,
            LinkColor = Color.FromArgb(0, 88, 208),
        };
        website.LinkClicked += (s, e) =>
        {
            try { Process.Start(new ProcessStartInfo("https://txzdmm.github.io/site/") { UseShellExecute = true }); }
            catch (Exception ex) { ConfigStore.Log("官网链接打开失败：" + ex.Message); }
        };
        Controls.Add(website);
        y += 26;
        y = AddSeparator(y);

        // 意见反馈
        AddLabel(x, y, w, "意见反馈", 9.5f, FontStyle.Bold, Color.Black);
        y += 20;
        var link = new LinkLabel
        {
            Text = "点击跳转 52pojie 搜索 timedis",
            Location = new Point(x, y),
            AutoSize = true,
            LinkColor = Color.FromArgb(0, 88, 208),
            ActiveLinkColor = Color.Red,
        };
        link.LinkClicked += (s, e) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://www.52pojie.cn/search.php?mod=forum&srchtxt=timedis")
                {
                    UseShellExecute = true,
                });
            }
            catch { /* 无法打开浏览器时静默 */ }
        };
        Controls.Add(link);
        y += 26;
        y = AddSeparator(y);

        // 支持 CMD + 命令列表
        AddLabel(x, y, w, "支持 CMD（命令行）操作，可用命令：", 9.5f, FontStyle.Bold, Color.Black);
        y += 22;
        string cmds =
            "  timedis                    启动时钟\n" +
            "  timedis exit               退出运行中的时钟（兼容 -exit / -e）\n" +
            "  timedis setting            打开设置面板（兼容 -settings / -s）\n" +
            "  timedis -pierce [on|off]   鼠标穿透（缺省=切换）\n" +
            "  timedis -top [on|off]      始终置顶\n" +
            "  timedis -sec [on|off]      显示秒数\n" +
            "  timedis -hour [on|off]     24 小时制\n" +
            "  timedis -autostart [on|off] 开机自启\n" +
            "  timedis -pos 左上|右上|左下|右下  四角定位\n" +
            "  timedis -opacity 10~100    窗口透明度\n" +
            "  timedis -fontsize 12~288   字体大小（像素）\n" +
            "  timedis testclock         测试第一条提醒\n" +
            "  timedis avoid [on|off]   鼠标躲避\n" +
            "  timedis pause10/120      暂停提醒\n" +
            "  timedis -help / -h         显示帮助";
        AddCmdBlock(x, y, w, cmds);
        y += 190;
        y = AddSeparator(y);

        // AI 使用报告
        AddLabel(x, y, w, "AI 使用报告", 9.5f, FontStyle.Bold, Color.Black);
        y += 20;
        AddLabel(x, y, w,
            "本程序源码由作者（" + Author + "）编写，代码完成后使用 AI 进行整理；" +
            "README 等其余文档由 AI 编写。因编码过程中错误较多，AI 执行了代码重排序与修正。",
            9f, FontStyle.Regular, Color.FromArgb(40, 40, 40));
        y += 52;

        // 关闭按钮
        var ok = new Button
        {
            Text = "关闭",
            Location = new Point(x + w - 90, y),
            Size = new Size(90, 30),
        };
        ok.Click += (s, e) => Close();
        Controls.Add(ok);
        y += 40;

        AutoScrollMinSize = new Size(0, y);
    }

    /// <summary>以分隔线（横线）分隔各分区。</summary>
    private int AddSeparator(int y)
    {
        var line = new Label
        {
            Location = new Point(12, y + 4),
            Size = new Size(ClientSize.Width - 24, 1),
            BorderStyle = BorderStyle.Fixed3D,
        };
        Controls.Add(line);
        return y + 16;
    }

    private Label AddLabel(int x, int y, int w, string text, float size, FontStyle style, Color color)
    {
        var l = new Label
        {
            Text = text,
            Location = new Point(x, y),
            Width = w,
            AutoSize = true,   // 高度自适应，避免大字号标题被默认高度裁剪/遮挡
            Font = new Font("Microsoft YaHei UI", size, style),
            ForeColor = color,
        };
        Controls.Add(l);
        return l;
    }

    /// <summary>只读命令列表块。</summary>
    private void AddCmdBlock(int x, int y, int w, string text)
    {
        var box = new TextBox
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, 182),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(248, 250, 252),
            ForeColor = Color.FromArgb(30, 30, 30),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9f),
        };
        Controls.Add(box);
    }
}
