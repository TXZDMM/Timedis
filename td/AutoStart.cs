using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Timedis;

/// <summary>
/// 开机自启：优先用户级注册表 Run 键（无需管理员权限），
/// 若组策略限制注册表写入则降级为启动文件夹快捷方式。
/// </summary>
public static class AutoStart
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "TimedisClock";
    private const string ShortcutName = "TimedisClock.lnk";

    public static string CurrentExePath
    {
        get
        {
            try
            {
                using (var proc = Process.GetCurrentProcess())
                {
                    string f = proc.MainModule?.FileName ?? "";
                    if (f.Length > 0) return f;
                }
            }
            catch { /* 取不到进程路径时回退 */ }
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "timedis.exe");
        }
    }

    /// <summary>判断自启当前是否生效（注册表值存在且指向当前 exe，或启动文件夹快捷方式存在）。</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            object? v = key?.GetValue(ValueName);
            if (v is string s && SamePath(Unquote(s), CurrentExePath)) return true;
        }
        catch { /* 读注册表失败则继续检查快捷方式 */ }

        return File.Exists(StartupShortcutPath());
    }

    public static void SetEnabled(bool enable)
    {
        string exe = CurrentExePath;
        if (enable)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, true);
                key?.SetValue(ValueName, "\"" + exe + "\"");
                DeleteStartupShortcut(); // 已走注册表，清理旧的快捷方式
                return;
            }
            catch
            {
                // 注册表被组策略限制 → 降级启动文件夹快捷方式
                CreateStartupShortcut(exe);
            }
        }
        else
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
                key?.DeleteValue(ValueName, false);
            }
            catch { /* 忽略 */ }
            DeleteStartupShortcut();
        }
    }

    private static string StartupShortcutPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), ShortcutName);

    private static void CreateStartupShortcut(string exe)
    {
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(StartupShortcutPath());
            shortcut.TargetPath = exe;
            shortcut.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
            shortcut.Save();
        }
        catch (Exception ex) when (ex is COMException || ex is InvalidCastException || ex is TargetInvocationException)
        {
            // COM 不可用（极少数精简系统）时放弃，不抛异常影响主流程
        }
    }

    private static void DeleteStartupShortcut()
    {
        try
        {
            string p = StartupShortcutPath();
            if (File.Exists(p)) File.Delete(p);
        }
        catch { /* 忽略 */ }
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static string Unquote(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"') return s.Substring(1, s.Length - 2);
        return s;
    }
}
