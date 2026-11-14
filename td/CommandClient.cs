using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Security.Cryptography;

namespace Timedis;

/// <summary>跨进程命令码：通过全局注册消息 + 窗口句柄发送给主实例。</summary>
public enum Cmd
{
    Exit = 1,
    OpenSettings = 2,
    TogglePierce = 3,     // data: 1=开 0=关 -1=切换
    ToggleTopmost = 4,
    ToggleSeconds = 5,
    SetPosition = 6,      // data: 0=左上 1=右上 2=左下 3=右下
    SetOpacity = 7,       // data: 10-100
    SetFontSize = 8,      // data: 像素
    SetAutoStart = 9,     // data: 1/0
    Toggle24Hour = 10,    // data: 1=24h 0=12h
    SetScreen = 11,       // data: 屏幕索引
        TestClock = 12,
        ToggleAvoidance = 13,
        PauseClock = 14,     // data: 10=10分钟 120=120分钟 -1=当天
}

/// <summary>
/// 命令行入口：带参数启动时不创建窗口，向已运行主实例发送命令后立即退出。
/// 查找方式：枚举窗口，匹配固定标题「TimedisClock」且进程名为 timedis。
/// </summary>
public static class CommandClient
{
    public static readonly string InstanceKey = CreateInstanceKey();
    public static readonly string WindowTitle = "TimedisClock_" + InstanceKey;
    private const string CmdMessageName = "TimedisCommandMessage";
    private static uint? _msgId;

    private static string CreateInstanceKey()
    {
        string path;
        try { path = Process.GetCurrentProcess().MainModule?.FileName ?? AppDomain.CurrentDomain.BaseDirectory; }
        catch { path = AppDomain.CurrentDomain.BaseDirectory; }
        byte[] bytes = SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
        return BitConverter.ToString(bytes, 0, 6).Replace("-", "");
    }

    /// <summary>发送命令。返回 false 表示未找到运行中的时钟实例。</summary>
    public static bool Send(Cmd cmd, int data = -1)
    {
        IntPtr hwnd = FindMainWindow();
        if (hwnd == IntPtr.Zero) return false;

        _msgId ??= Native.RegisterWindowMessage(CmdMessageName);
        Native.SendMessage(hwnd, _msgId.Value, (IntPtr)(int)cmd, (IntPtr)data);
        return true;
    }

    private static IntPtr FindMainWindow()
    {
        IntPtr found = IntPtr.Zero;
        Native.EnumWindows((h, l) =>
        {
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return true;

            int len = Native.GetWindowTextLength(h);
            if (len > 0 && len < 256)
            {
                var sb = new StringBuilder(len + 1);
                Native.GetWindowText(h, sb, sb.Capacity);
                if (sb.ToString() == WindowTitle && IsTimedisProcess(pid))
                {
                    found = h;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool IsTimedisProcess(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return string.Equals(p.ProcessName, "timedis", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 解析布尔参数：args[1] 为 on/off/toggle；缺省 toggle（-1）。
    /// </summary>
    public static int ParseBoolArg(string[] args, int defaultValue = -1)
    {
        if (args.Length > 1)
        {
            string v = args[1].ToLowerInvariant();
            if (v == "on" || v == "1" || v == "true") return 1;
            if (v == "off" || v == "0" || v == "false") return 0;
        }
        return defaultValue;
    }
}
