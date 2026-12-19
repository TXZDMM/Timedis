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

    private const string ProductId = "Timedis-bate";

    private static string CreateInstanceKey()
    {
        // 同一目录下的五个框架变体属于同一产品：共用实例键，命令行/互斥锁才能互通
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        try
        {
            string? exe = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(exe))
                dir = Path.GetDirectoryName(exe) ?? dir;
        }
        catch { }
        string normalized;
        try { normalized = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { normalized = dir; }
        string key = ProductId + "|" + normalized.ToUpperInvariant();
        using var sha = SHA256.Create();
        byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
        return BitConverter.ToString(bytes, 0, 6).Replace("-", "");
    }

    /// <summary>发送命令：只投递到目标窗口队列，不等待 UI 线程处理完成</summary>
    public static bool Send(Cmd cmd, int data = -1)
    {
        IntPtr hwnd = FindMainWindow();
        if (hwnd == IntPtr.Zero) return false;

        _msgId ??= Native.RegisterWindowMessage(CmdMessageName);
        if (_msgId.Value == 0) return false;
        // UIPI 会拦截低权限进程发给高权限窗口的消息：投递失败必须返回 false，不能只看是否找到窗口
        // 用 PostMessage 而不是阻塞式 SendMessageTimeout，避免首次构造设置窗体耗时较长被误判为未送达
        return Native.PostMessage(hwnd, _msgId.Value, (IntPtr)(int)cmd, (IntPtr)data);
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
                if (sb.ToString() == WindowTitle && IsSameProduct(pid))
                {
                    found = h;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>发送方与目标必须是同一目录下的 Timedis-bate 产品变体，避免同名程序互相干扰</summary>
    private static bool IsSameProduct(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            string? target = p.MainModule?.FileName;
            string? self = Process.GetCurrentProcess().MainModule?.FileName;
            if (target == null || self == null) return false;
            string targetFull = Path.GetFullPath(target);
            string selfFull = Path.GetFullPath(self);
            if (string.Equals(targetFull, selfFull, StringComparison.OrdinalIgnoreCase)) return true;
            string? targetDir = Path.GetDirectoryName(targetFull);
            string? selfDir = Path.GetDirectoryName(selfFull);
            if (!string.Equals(targetDir?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                                selfDir?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                                StringComparison.OrdinalIgnoreCase))
                return false;
            string name = Path.GetFileName(targetFull);
            return name.Equals("timedis2.exe", StringComparison.OrdinalIgnoreCase)
                || (name.StartsWith("timedis-bate v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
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
