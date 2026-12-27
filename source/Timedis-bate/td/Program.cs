using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Timedis;

internal static class Program
{

    /// <summary>全局互斥量句柄，生命周期覆盖整个主程序运行，防止多开</summary>
    private static Mutex? _mutex;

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

        // 独立动作（不依赖已运行实例）：交互终端 / PATH 安装与卸载 / 帮助
        if (args.Length > 0 && TryHandleStandalone(args)) return;

        // 带参数启动：命令行控制模式，不创建窗口 ----…
        if (args.Length > 0)
        {
            if (TryHandleCommand(args)) return;
            // 未知参数：忽略并继续按主程序启动
        }

        // 只有在真正要开界面时才检查目录可写性
        WarnIfNotWritable();
        // 无参数：直接启动时钟窗口（从 CMD 里敲 timedis 也启动 GUI…

        // 单实例保护
        if (!AcquireMutex()) return;

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // 保存失败只提示一次，避免反复弹窗打断使用
        ConfigStore.SaveFailed += msg => {
            if (ConfigStore.SuppressSaveFailurePrompt) return; // 关机/注销期间绝不弹窗阻塞系统
            try { MessageBox.Show(
                "设置保存失败：" + msg + "\n\n请检查程序所在目录是否可写。", "Timedis-bate",
                MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { } };

        var cfg = LoadConfigOnce();
        using var form = new MainForm(cfg);
        Application.Run(form);

        ReleaseMutex();
    }

    /// <summary>配置目录不可写时给出可见提示，避免设置静默丢失</summary>
    private static void WarnIfNotWritable()
    {
        try
        {
            if (ConfigStore.ProbeWritable()) return;
            MessageBox.Show(
                "当前程序所在目录不可写，设置将无法保存，日志也不会生成。\n\n" +
                "请把本程序放到可写的目录（例如用户目录、U 盘）后再运行。\n" +
                "程序仍可正常显示时钟。",
                "Timedis-bate", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch { }
    }

    /// <summary>处理不依赖运行实例的独立动作，返回 true 表示已经处理完毕</summary>
    private static bool TryHandleStandalone(string[] args)
    {
        string a = args[0].ToLowerInvariant();
        switch (a)
        {
            case "shell":
            case "-i":
            case "--interactive":
                RunInteractiveTerminal();
                return true;

            case "install-path":
                ModifyPath(install: true);
                return true;

            case "uninstall-path":
                ModifyPath(install: false);
                return true;

            case "-help":
            case "--help":
            case "-h":
            case "-?":
            case "help":
                ShowHelp();
                return true;
        }
        return false;
    }

    /// <summary>把程序目录加入/移出当前用户 PATH</summary>
    private static void ModifyPath(bool install)
    {
        string exe = AutoStart.CurrentExePath;
        string? directory = Path.GetDirectoryName(exe);
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            ShowNotRunning("找不到程序目录，PATH 未修改。");
            return;
        }
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Environment");
            if (key == null) { ShowNotRunning("无法写入当前用户环境变量。"); return; }
            string path = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? "";
            string[] items = path.Split(';').Where(s => s.Trim().Trim('"').Length > 0).ToArray();
            bool exists = items.Any(item => SameDir(item, directory));
            if (install && exists) { ShowNotRunning("该程序目录已经在 PATH 中。"); return; }
            if (!install && !exists) { ShowNotRunning("该程序目录不在 PATH 中。"); return; }

            string merged = install
                ? (items.Length == 0 ? directory : string.Join(";", items) + ";" + directory)
                : string.Join(";", items.Where(item => !SameDir(item, directory)));
            key.SetValue("Path", merged, RegistryValueKind.ExpandString);
            BroadcastEnvironmentChange();
            ConfigStore.Log((install ? "已将" : "已从") + "当前用户 PATH " + (install ? "加入" : "移除") + "程序目录：" + directory);
            ShowNotRunning(install
                ? "已加入 PATH。请关闭并重新打开命令行窗口后生效。"
                : "已从 PATH 移除。请关闭并重新打开命令行窗口后生效。");
        }
        catch (Exception ex)
        {
            ConfigStore.Log("修改 PATH 失败：" + ex.Message);
            ShowNotRunning("修改 PATH 失败：" + ex.Message);
        }
    }

    private static bool SameDir(string item, string directory)
    {
        try
        {
            string candidate = item.Trim().Trim('"');
            return candidate.Length > 0 &&
                   string.Equals(Path.GetFullPath(candidate).TrimEnd('\\'),
                       Path.GetFullPath(directory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static void BroadcastEnvironmentChange()
    {
        IntPtr env = Marshal.StringToHGlobalUni("Environment");
        try { SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, env, 0x0002, 5000, out _); }
        finally { Marshal.FreeHGlobal(env); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeout, out IntPtr result);

    private static void RunInteractiveTerminal()
    {
        if (!AttachConsole(AttachParentConsole)) AllocConsole();
        try
        {
            Console.SetIn(new StreamReader(Console.OpenStandardInput()));
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.WriteLine("Timedis-bate 交互终端。输入 help 查看命令，输入 exit 退出。\n");
            ShowTerminalCommands();
            while (true)
            {
                Console.Write("timedis2> ");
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
        finally
        {
            FreeConsole();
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
        Console.WriteLine("  exit              退出终端（不关闭时钟；关时钟用 -exit）");
        Console.WriteLine("  help              显示本帮助\n");
    }

    private const uint AttachParentConsole = 0xFFFFFFFF;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    /// <summary>解析命令行指令</summary>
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

            default:
                return false;
        }

        if (notRunning) ShowNotRunning("命令未送达：未找到正在运行的时钟，或目标进程未接受控制消息。");
        return true;
    }

    private static AppConfig? _loadedConfig;

    /// <summary>配置只读一次：互斥判断和窗体初始化共用同一份对象</summary>
    private static AppConfig LoadConfigOnce() => _loadedConfig ??= ConfigStore.Load();

    private static bool AcquireMutex()
    {
        if (LoadConfigOnce().AllowMultipleInstances) return true;
        // 用 Local 命名空间：桌面程序只需同会话单实例，Global…
        string mutexName = @"Local\timedis_mutex_" + CommandClient.InstanceKey;
        try
        {
            _mutex = new Mutex(true, mutexName, out bool createdNew);
            if (!createdNew) { _mutex.Dispose(); _mutex = null; }
            return createdNew;
        }
        catch
        {
            // Global 命名空间不可用时（极少数会话隔离场景）降级为进程命名空间
            try
            {
                _mutex = new Mutex(true, "timedis_mutex_" + CommandClient.InstanceKey, out bool createdNew);
                if (!createdNew) { _mutex.Dispose(); _mutex = null; }
                return createdNew;
            }
            catch
            {
                return true;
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

    private static void ShowNotRunning(string message)
    {
        MessageBox.Show(message, "Timedis-bate", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void ShowHelp()
    {
        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0.0";
        string help =
            "Timedis-bate 课堂时钟 - 命令行控制  (v" + version + ")\n" +
            "================================\n\n" +
            "  timedis2                  启动时钟（无参数，等同双击）\n" +
            "  timedis2 shell            在当前命令行打开交互终端\n" +
            "  timedis2 exit             退出正在运行的时钟（兼容 -exit / -e）\n" +
            "  timedis2 setting          打开设置面板（兼容 -settings / -s）\n" +
            "  timedis2 -pierce [on|off] 鼠标穿透（缺省=切换）\n" +
            "  timedis2 -top   [on|off]  始终置顶（缺省=切换）\n" +
            "  timedis2 -sec   [on|off]  显示秒数（缺省=切换）\n" +
            "  timedis2 -hour  [on|off]  24小时制（缺省=切换）\n" +
            "  timedis2 -autostart [on|off] 开机自启（缺省=切换）\n" +
            "  timedis2 -pos  左上|右上|左下|右下  四角定位\n" +
            "  timedis2 -opacity 10~100  窗口透明度\n" +
            "  timedis2 -fontsize 12~288 字体大小(像素)\n" +
            "  timedis2 testclock        测试第一条时钟提醒\n" +
            "  timedis2 avoid [on|off]   鼠标躲避\n" +
            "  timedis2 pause10 / pause120 / pauseday  暂停提醒\n" +
            "  timedis2 install-path     把程序目录加入当前用户 PATH（手动执行才修改）\n" +
            "  timedis2 uninstall-path   从当前用户 PATH 移除程序目录\n" +
            "  timedis2 -help / -h       显示本帮助\n\n" +
            "说明：带参数启动时不会新建窗口，指令直接作用于正在运行的时钟实例；\n" +
            "参数不区分大小写。";
        MessageBox.Show(help, "Timedis-bate 命令行帮助",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
