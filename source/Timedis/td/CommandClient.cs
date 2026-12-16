using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Security.Cryptography;

namespace Timedis;

/// <summary>跨进程命令码：通过进程私有注册消息 + 窗口句柄发送给主实例</summary>
public enum Cmd
{
    Exit = 1,
    OpenSettings = 2,
    TogglePierce = 3,
    ToggleTopmost = 4,
    ToggleSeconds = 5,
    SetPosition = 6,
    SetOpacity = 7,
    SetFontSize = 8,
    SetAutoStart = 9,
    Toggle24Hour = 10,
    TestClock = 12,
    ToggleAvoidance = 13,
    PauseClock = 14,
}

/// <summary>命令行入口：带参数启动时不创建窗口，向已运行主实例发送命令后立即退出</summary>
public static class CommandClient
{
    public static readonly string InstanceKey = CreateInstanceKey();
    public static readonly string WindowTitle = "TimedisClock_" + InstanceKey;
    public static readonly string CmdMessageName = "TimedisCommandMessage_" + InstanceKey;
    private static uint? _msgId;

    private static string CreateInstanceKey()
    {
        string path;
        try { path = Process.GetCurrentProcess().MainModule?.FileName ?? AppDomain.CurrentDomain.BaseDirectory; }
        catch { path = AppDomain.CurrentDomain.BaseDirectory; }
        byte[] bytes = SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
        return BitConverter.ToString(bytes, 0, 6).Replace("-", "");
    }

    /// <summary>发送命令</summary>
    public static bool Send(Cmd cmd, int data = -1)
    {
        IntPtr hwnd = FindMainWindow();
        if (hwnd == IntPtr.Zero) return false;

        _msgId ??= Native.RegisterWindowMessage(CmdMessageName);
        // UIPI 会拦截低权限进程发给高权限窗口的消息：必须看返回值，不能只要找到窗口就算成功
        IntPtr result;
        IntPtr ok = Native.SendMessageTimeout(hwnd, _msgId.Value, (IntPtr)(int)cmd, (IntPtr)data,
            Native.SMTO_BLOCK | Native.SMTO_ABORTIFHUNG, 3000, out result);
        return ok != IntPtr.Zero;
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
                if (sb.ToString() == WindowTitle && IsSameExecutable(pid))
                {
                    found = h;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>发送方与目标必须是同一个可执行文件，避免同名程序互相干扰</summary>
    private static bool IsSameExecutable(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            // 只比完整 exe 路径：不依赖进程名，改名（含 Timedis-bate 的…
            string? target = p.MainModule?.FileName;
            string? self = Process.GetCurrentProcess().MainModule?.FileName;
            if (target == null || self == null) return false;
            return string.Equals(Path.GetFullPath(target), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>解析布尔参数：args[1] 为 on/off/toggle；缺省 toggle（-1）</summary>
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
