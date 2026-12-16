using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Windows.Forms;

namespace Timedis;

/// <summary>Beta 版专用能力：自定义提示音、完成命令、窗口状态检测、文本换行</summary>
internal static class Beta
{
    private static SoundPlayer? _player;

    /// <summary>自定义提示音：userdata 目录下的音频文件；为空或不存在时回退内置提示音</summary>
    public static void PlaySound(AppConfig cfg) => PlaySound(cfg.CustomSoundFile);

    /// <summary>按每条提醒配置播放提示音</summary>
    public static void PlaySound(string? soundFile)
    {
        string name = (soundFile ?? "").Trim();
        if (name.Length == 0)
        {
            SystemSounds.Exclamation.Play();
            return;
        }
        string path;
        try
        {
            string root = Path.GetFullPath(AppConfig.UserDataDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            path = Path.GetFullPath(Path.Combine(AppConfig.UserDataDir, name));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                ConfigStore.Log("自定义提示音路径超出用户数据目录，已改用系统提示音");
                SystemSounds.Exclamation.Play();
                return;
            }
        }
        catch (Exception ex)
        {
            ConfigStore.Log("自定义提示音路径无效：" + ex.Message);
            SystemSounds.Exclamation.Play();
            return;
        }
        if (!File.Exists(path))
        {
            ConfigStore.Log("找不到自定义提示音，改用系统提示音：" + path);
            SystemSounds.Exclamation.Play();
            return;
        }
        try
        {
            _player?.Dispose();
            _player = new SoundPlayer(path);
            _player.Play();
        }
        catch (Exception ex)
        {
            ConfigStore.Log("播放自定义提示音失败：" + ex.Message);
            SystemSounds.Exclamation.Play();
        }
    }

    /// <summary>提醒结束后执行命令行（可选管理员）</summary>
    public static void RunCommand(AppConfig cfg) => RunCommand(cfg.CmdText, cfg.CmdAsAdmin);

    /// <summary>按每条提醒配置执行命令行</summary>
    public static void RunCommand(string? cmdText, bool asAdmin, bool isTest = false)
    {
        string cmd = (cmdText ?? "").Trim();
        if (cmd.Length == 0)
        {
            if (isTest) ConfigStore.Log("未设置提醒后命令，已跳过");
            return;
        }
        if (isTest)
        {
            // 测试只验证提醒显示与动效，绝不执行用户命令（尤其是管理员命令），避免误改系统
            ConfigStore.Log("测试模式不执行提醒后命令：" + cmd);
            return;
        }
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c " + cmd,
                UseShellExecute = asAdmin,
                CreateNoWindow = !asAdmin,
                WindowStyle = asAdmin ? ProcessWindowStyle.Normal : ProcessWindowStyle.Hidden,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
            };
            if (asAdmin) psi.Verb = "runas";
            Process.Start(psi);
            ConfigStore.Log("已执行提醒后命令：" + cmd + (asAdmin ? "（管理员）" : ""));
        }
        catch (Exception ex)
        {
            ConfigStore.Log("执行提醒后命令失败：" + ex.Message);
        }
    }

    /// <summary>前景窗口是否占满所在显示器（全屏应用判定）；桌面/托盘窗口不算</summary>
    public static bool IsFullscreen(IntPtr hwnd, out Rectangle rect)
    {
        rect = Rectangle.Empty;
        if (hwnd == IntPtr.Zero || !Native.IsWindowVisible(hwnd)) return false;
        if (!Native.GetWindowRect(hwnd, out Native.RECT r)) return false;
        rect = new Rectangle(r.Left, r.Top, r.Width, r.Height);
        var screen = Screen.FromHandle(hwnd);
        var b = screen.Bounds;
        return Math.Abs(rect.Left - b.Left) <= 2 && Math.Abs(rect.Top - b.Top) <= 2
               && Math.Abs(rect.Width - b.Width) <= 2 && Math.Abs(rect.Height - b.Height) <= 2;
    }

    /// <summary>是否"铺满工作区"：最大化窗口、全屏阅读、带黑边放映都属于这一类</summary>
    public static bool CoversWorkArea(IntPtr hwnd, out Rectangle rect)
    {
        rect = Rectangle.Empty;
        if (hwnd == IntPtr.Zero || !Native.IsWindowVisible(hwnd)) return false;
        if (!Native.GetWindowRect(hwnd, out Native.RECT r)) return false;
        rect = new Rectangle(r.Left, r.Top, r.Width, r.Height);
        var wa = Screen.FromHandle(hwnd).WorkingArea;
        if (rect.Width < wa.Width * 0.95 || rect.Height < wa.Height * 0.95) return false;
        return rect.Left <= wa.Left + 2 && rect.Top <= wa.Top + 2
               && rect.Right >= wa.Right - 2 && rect.Bottom >= wa.Bottom - 2;
    }

    /// <summary>按像素宽度把文本拆成多行：中文可逐字断，英文单词尽量整体换行不拆开；超过 maxLines 时提前停止并标记 truncated</summary>
    public static List<string> WrapLines(Graphics g, string text, Font font, float maxWidth,
        int maxLines, out bool truncated)
    {
        var lines = new List<string>();
        truncated = false;
        if (maxLines < 1) maxLines = 1;
        if (string.IsNullOrEmpty(text) || maxWidth <= 0)
        {
            if (text != null) lines.Add(text);
            return lines;
        }
        var format = StringFormat.GenericTypographic;
        int pos = 0, n = text.Length;
        while (pos < n)
        {
            if (lines.Count >= maxLines) { truncated = true; break; }
            int nl = text.IndexOf('\n', pos);
            int lineEnd = nl < 0 ? n : nl;
            if (pos == lineEnd)
            {
                lines.Add("");
                pos = nl >= 0 ? nl + 1 : lineEnd;
                continue;
            }
            int p = pos;
            while (p < lineEnd)
            {
                if (lines.Count >= maxLines) { truncated = true; break; }
                int lo = 1, hi = lineEnd - p, best = 0;
                while (lo <= hi)
                {
                    int mid = (lo + hi) / 2;
                    string sub = text.Substring(p, mid);
                    float w = g.MeasureString(sub, font, PointF.Empty, format).Width;
                    if (w <= maxWidth) { best = mid; lo = mid + 1; }
                    else hi = mid - 1;
                }
                int take = best > 0 ? best : 1;
                if (p + take < lineEnd && take > 1)
                {
                    int segEnd = p + take;
                    int sp = -1;
                    for (int i = segEnd - 1; i >= p; i--)
                    {
                        if (text[i] == ' ') { sp = i; break; }
                    }
                    if (sp > p && sp - p >= take / 2)
                    {
                        bool asciiTail = true;
                        for (int i = sp + 1; i < segEnd; i++)
                        {
                            char tc = text[i];
                            if (tc > 0x7F || !char.IsLetterOrDigit(tc)) { asciiTail = false; break; }
                        }
                        if (asciiTail) take = sp - p;
                    }
                }
                if (take < 1) take = 1;
                lines.Add(text.Substring(p, take).TrimEnd());
                p += take;
                while (p < lineEnd && text[p] == ' ') p++;
            }
            if (truncated) break;
            if (nl < 0) break;
            pos = nl + 1;
        }
        if (lines.Count == 0) lines.Add("");
        return lines;
    }
}
