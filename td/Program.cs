using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Timedis;

internal static class Program
{
    private const string MutexName = @"Global\timedis_mutex";

    /// <summary>全局互斥量句柄，生命周期覆盖整个主程序运行，防止多开。</summary>
    private static Mutex? _mutex;

    private static readonly string CrashLogPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "timedis", "crash.log");

    [STAThread]
    private static void Main(string[] args)
    {
        // 全局异常记录：定位未处理异常，便于诊断
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
                File.AppendAllText(CrashLogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [Unhandled] " + e.ExceptionObject + "\n");
            }
            catch { }
        };
        Application.ThreadException += (s, e) =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
                File.AppendAllText(CrashLogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [Thread] " + e.Exception + "\n");
            }
            catch { }
        };
        // ---- 带参数启动：命令行控制模式，不创建窗口 ----
        if (args.Length > 0)
        {
            if (TryHandleCommand(args)) return;
            // 未知参数：忽略并继续按主程序启动
        }

        // ---- 单实例保护 ----
        if (!AcquireMutex()) return; // 已有实例运行，直接退出

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var form = new MainForm();
        Application.Run(form);

        ReleaseMutex();
    }

    /// <summary>解析命令行指令。返回 true 表示已作为命令处理（无论成功与否）。</summary>
    private static bool TryHandleCommand(string[] args)
    {
        string a = args[0].ToLowerInvariant();
        bool notRunning = false;

        switch (a)
        {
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
        try
        {
            _mutex = new Mutex(true, MutexName, out bool createdNew);
            return createdNew;
        }
        catch
        {
            // Global 命名空间不可用时（极少数会话隔离场景）降级为进程命名空间
            try
            {
                _mutex = new Mutex(true, "timedis_mutex", out bool createdNew);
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
            "  timedis -exit / -e       退出正在运行的时钟\n" +
            "  timedis -settings / -s   打开设置面板\n" +
            "  timedis -pierce [on|off] 鼠标穿透（缺省=切换）\n" +
            "  timedis -top   [on|off]  始终置顶（缺省=切换）\n" +
            "  timedis -sec   [on|off]  显示秒数（缺省=切换）\n" +
            "  timedis -hour  [on|off]  24小时制（缺省=切换）\n" +
            "  timedis -autostart [on|off] 开机自启（缺省=切换）\n" +
            "  timedis -pos  左上|右上|左下|右下  四角定位\n" +
            "  timedis -opacity 10~100  窗口透明度\n" +
            "  timedis -fontsize 12~288 字体大小(像素)\n" +
            "  timedis -help / -h       显示本帮助\n\n" +
            "说明：参数不区分大小写；带参数启动时不会新建窗口，\n" +
            "所有指令直接作用于正在运行的时钟实例。";
        MessageBox.Show(help, "Timedis 命令行帮助",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
