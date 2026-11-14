using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Timedis;

internal static class Program
{

    /// <summary>全局互斥量句柄，生命周期覆盖整个主程序运行，防止多开。</summary>
    private static Mutex? _mutex;
    private const uint AttachParentConsole = 0xFFFFFFFF;

    [STAThread]
    private static void Main(string[] args)
    {
        // 全局异常记录：定位未处理异常，便于诊断
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try
            {
                ConfigStore.Log("[Unhandled] " + e.ExceptionObject);
            }
            catch { }
        };
        Application.ThreadException += (s, e) =>
        {
            try
            {
                ConfigStore.Log("[Thread] " + e.Exception);
            }
            catch { }
        };
        RegisterCommandPath();
        // ---- 带参数启动：命令行控制模式，不创建窗口 ----
        if (args.Length > 0)
        {
            if (TryHandleCommand(args)) return;
            // 未知参数：忽略并继续按主程序启动
        }
        else if (AttachConsole(AttachParentConsole))
        {
            RunInteractiveTerminal();
            FreeConsole();
            return;
        }

        // ---- 单实例保护 ----
        if (!AcquireMutex()) return; // 已有实例运行，直接退出

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var form = new MainForm();
        Application.Run(form);

        ReleaseMutex();
    }

    private static void RegisterCommandPath()
    {
        try
        {
            string exe = AutoStart.CurrentExePath;
            string? directory = Path.GetDirectoryName(exe);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;

            using var key = Registry.CurrentUser.CreateSubKey(@"Environment", writable: true);
            if (key == null) return;
            string path = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? "";
            bool exists = path.Split(';').Any(item =>
            {
                string candidate = item.Trim().Trim('"');
                try { return candidate.Length > 0 && string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            });
            if (exists) return;

            key.SetValue("Path", string.IsNullOrWhiteSpace(path) ? directory : directory + ";" + path.TrimStart(';'), RegistryValueKind.ExpandString);
            IntPtr env = Marshal.StringToHGlobalUni("Environment");
            try { SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, env, 0x0002, 5000, out _); }
            finally { Marshal.FreeHGlobal(env); }
            ConfigStore.Log("已将命令目录加入当前用户 PATH：" + directory);
        }
        catch (Exception ex)
        {
            ConfigStore.Log("注册命令行 PATH 失败：" + ex.Message);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeout, out IntPtr result);

    private static void RunInteractiveTerminal()
    {
        Console.SetIn(new StreamReader(Console.OpenStandardInput()));
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        Console.WriteLine("TIMDIS 交互终端。输入 help 查看命令，输入 exit 退出。\n");
        ShowTerminalCommands();
        while (true)
        {
            Console.Write("TIMDIS> ");
            string? line = Console.ReadLine();
            if (line == null || string.Equals(line.Trim(), "exit", StringComparison.OrdinalIgnoreCase)) break;
            string[] command = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (command.Length == 0) continue;
            if (string.Equals(command[0], "help", StringComparison.OrdinalIgnoreCase))
            {
                ShowTerminalCommands();
                continue;
            }
            if (!TryHandleCommand(command)) Console.WriteLine("未知命令。输入 help 查看命令列表。");
        }
    }

    private static void ShowTerminalCommands()
    {
        Console.WriteLine("  setting           打开设置");
        Console.WriteLine("  testclock         测试第一条提醒");
        Console.WriteLine("  -pierce [on|off]  鼠标穿透");
        Console.WriteLine("  avoid [on|off]    鼠标躲避");
        Console.WriteLine("  pause10           临时关闭10分钟");
        Console.WriteLine("  pause120          临时关闭120分钟");
        Console.WriteLine("  pauseday          当天关闭提醒");
        Console.WriteLine("  help / exit       帮助 / 退出终端\n");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    /// <summary>解析命令行指令。返回 true 表示已作为命令处理（无论成功与否）。</summary>
    private static bool TryHandleCommand(string[] args)
    {
        string a = args[0].ToLowerInvariant();
        bool notRunning = false;

        switch (a)
        {
            case "setting":
            case "settings":
                if (!CommandClient.Send(Cmd.OpenSettings)) notRunning = true;
                break;

            case "exit":
                if (!CommandClient.Send(Cmd.Exit)) notRunning = true;
                break;

            case "testclock":
                if (!CommandClient.Send(Cmd.TestClock)) notRunning = true;
                break;

            case "avoid":
            case "avoidance":
                if (!CommandClient.Send(Cmd.ToggleAvoidance, CommandClient.ParseBoolArg(args))) notRunning = true;
                break;

            case "pause10":
                if (!CommandClient.Send(Cmd.PauseClock, 10)) notRunning = true;
                break;

            case "pause120":
                if (!CommandClient.Send(Cmd.PauseClock, 120)) notRunning = true;
                break;

            case "pauseday":
                if (!CommandClient.Send(Cmd.PauseClock, -1)) notRunning = true;
                break;

            case "-exit":
            case "-e":
                if (!CommandClient.Send(Cmd.Exit)) notRunning = true;
                break;

            case "-settings":
            case "-s":
                if (!CommandClient.Send(Cmd.OpenSettings)) notRunning = true;
                break;

            case "-pierce":
            case "-p":
                if (!CommandClient.Send(Cmd.TogglePierce, CommandClient.ParseBoolArg(args))) notRunning = true;
                break;

            case "-top":
                if (!CommandClient.Send(Cmd.ToggleTopmost, CommandClient.ParseBoolArg(args))) notRunning = true;
                break;

            case "-sec":
                if (!CommandClient.Send(Cmd.ToggleSeconds, CommandClient.ParseBoolArg(args))) notRunning = true;
                break;

            case "-pos":
            {
                int idx = -1;
                if (args.Length > 1)
                {
                    string p = args[1].ToLowerInvariant();
                    idx = p switch
                    {
                        "tl" or "左上" => 0,
                        "tr" or "右上" => 1,
                        "bl" or "左下" => 2,
                        "br" or "右下" => 3,
                        _ => -1,
                    };
                }
                if (idx < 0) { ShowHelp(); return true; }
                if (!CommandClient.Send(Cmd.SetPosition, idx)) notRunning = true;
                break;
            }

            case "-opacity":
            {
                if (args.Length < 2 || !int.TryParse(args[1], out int v)) { ShowHelp(); return true; }
                v = JsonMini.Clamp(v, 10, 100);
                if (!CommandClient.Send(Cmd.SetOpacity, v)) notRunning = true;
                break;
            }

            case "-fontsize":
            {
                if (args.Length < 2 || !int.TryParse(args[1], out int v)) { ShowHelp(); return true; }
                v = JsonMini.Clamp(v, 12, 288);
                if (!CommandClient.Send(Cmd.SetFontSize, v)) notRunning = true;
                break;
            }

            case "-autostart":
                if (!CommandClient.Send(Cmd.SetAutoStart, CommandClient.ParseBoolArg(args))) notRunning = true;
                break;

            case "-hour":
                if (!CommandClient.Send(Cmd.Toggle24Hour, CommandClient.ParseBoolArg(args))) notRunning = true;
                break;

            case "-help":
            case "-h":
            case "-?":
                ShowHelp();
                return true;

            default:
                return false; // 非命令参数，按主程序启动
        }

        if (notRunning) ShowNotRunning();
        return true;
    }

    private static bool AcquireMutex()
    {
        if (ConfigStore.Load().AllowMultipleInstances) return true;
        string mutexName = @"Global\timedis_mutex_" + CommandClient.InstanceKey;
        try
        {
            _mutex = new Mutex(true, mutexName, out bool createdNew);
            return createdNew;
        }
        catch
        {
            // Global 命名空间不可用时（极少数会话隔离场景）降级为进程命名空间
            try
            {
                _mutex = new Mutex(true, "timedis_mutex_" + CommandClient.InstanceKey, out bool createdNew);
                return createdNew;
            }
            catch
            {
                return true; // 极端情况下不阻塞启动
            }
        }
    }

    private static void ReleaseMutex()
    {
        try
        {
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
        }
        catch { /* 忽略 */ }
    }

    private static void ShowNotRunning()
    {
        MessageBox.Show("Timedis 时钟当前未在运行。", "Timedis",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void ShowHelp()
    {
        string help =
            "Timedis 课堂时钟 - 命令行控制\n" +
            "================================\n\n" +
            "  timedis                  启动时钟（无参数）\n" +
            "  timedis exit             退出正在运行的时钟（兼容 -exit / -e）\n" +
            "  timedis setting          打开设置面板（兼容 -settings / -s）\n" +
            "  timedis -pierce [on|off] 鼠标穿透（缺省=切换）\n" +
            "  timedis -top   [on|off]  始终置顶（缺省=切换）\n" +
            "  timedis -sec   [on|off]  显示秒数（缺省=切换）\n" +
            "  timedis -hour  [on|off]  24小时制（缺省=切换）\n" +
            "  timedis -autostart [on|off] 开机自启（缺省=切换）\n" +
            "  timedis -pos  左上|右上|左下|右下  四角定位\n" +
            "  timedis -opacity 10~100  窗口透明度\n" +
            "  timedis -fontsize 12~288 字体大小(像素)\n" +
            "  TIMDIS testclock         测试第一条时钟提醒\n" +
            "  TIMDIS avoid [on|off]    鼠标躲避\n" +
            "  timedis -help / -h       显示本帮助\n\n" +
            "说明：首次启动会将程序目录加入当前用户 PATH；新开的 CMD 可从任意目录调用。\n" +
            "参数不区分大小写；带参数启动时不会新建窗口，\n" +
            "所有指令直接作用于正在运行的时钟实例。";
        MessageBox.Show(help, "Timedis 命令行帮助",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
