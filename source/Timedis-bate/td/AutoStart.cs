using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Timedis;

/// <summary>开机自启：优先用户级注册表 Run 键（无需管理员权限）…</summary>
public static class AutoStart
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // 旧版本用的公共名字，保留只做「兼容升级 + 按路径认领」，不再用于新建
    private const string LegacyValueName = "TimedisClock";
    private const string LegacyShortcutName = "TimedisClock.lnk";

    /// <summary>自身 exe 名（不含扩展名），用作自启项命名前缀</summary>
    private static string AppName
    {
        get
        {
            string name = Path.GetFileNameWithoutExtension(CurrentExePath);
            return string.IsNullOrWhiteSpace(name) ? "Timedis-bate" : name;
        }
    }

    private static string ValueName => AppName + "_autostart";
    private static string ShortcutName => AppName + ".lnk";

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
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "timedis2.exe");
        }
    }

    /// <summary>判断自启当前是否生效：本版本自己的值、或旧版公共值指向当前 exe…</summary>
    public static bool IsEnabled()
    {
        if (RunValuePointsToSelf(ValueName)) return true;
        if (RunValuePointsToSelf(LegacyValueName)) return true;
        return ShortcutPointsToSelf(ShortcutPath(ShortcutName)) || ShortcutPointsToSelf(ShortcutPath(LegacyShortcutName));
    }

    public static void SetEnabled(bool enable)
    {
        string exe = CurrentExePath;
        CleanupStaleEntries();
        if (enable)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
                key?.SetValue(ValueName, "\"" + exe + "\"");
                // 只清理指向自己的旧公共值，另一版本的自启项必须原样保留
                DeleteRunValueIfSelf(LegacyValueName);
                DeleteStartupShortcutIfSelf(ShortcutName);
                DeleteStartupShortcutIfSelf(LegacyShortcutName);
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
            DeleteRunValueIfSelf(LegacyValueName);
            DeleteStartupShortcutIfSelf(ShortcutName);
            DeleteStartupShortcutIfSelf(LegacyShortcutName);
            CleanupStaleEntries();
        }
    }

    /// <summary>清理已经指向不存在程序的开机启动项和启动文件夹快捷方式</summary>
    public static void CleanupStaleEntries()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key != null)
            {
                foreach (string name in key.GetValueNames())
                {
                    if (!IsOurRunName(name)) continue;
                    string? target = ReadRunValue(name);
                    if (string.IsNullOrEmpty(target)) continue;
                    if (File.Exists(target)) continue;
                    try
                    {
                        key.DeleteValue(name, false);
                        ConfigStore.Log("已清理失效的开机启动项：" + name);
                    }
                    catch { }
                }
            }
        }
        catch { }
        try
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (!Directory.Exists(dir)) return;
            foreach (string path in Directory.GetFiles(dir, "*.lnk"))
            {
                string fileName = Path.GetFileName(path);
                if (!IsOurShortcutName(fileName)) continue;
                string target = ReadShortcutTarget(path);
                if (target.Length == 0 || File.Exists(target)) continue;
                try
                {
                    File.Delete(path);
                    ConfigStore.Log("已清理失效的启动快捷方式：" + fileName);
                }
                catch { }
            }
        }
        catch { }
    }

    private static bool IsOurRunName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (string.Equals(name, LegacyValueName, StringComparison.OrdinalIgnoreCase)) return true;
        return name.EndsWith("_autostart", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsOurShortcutName(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return false;
        if (string.Equals(fileName, LegacyShortcutName, StringComparison.OrdinalIgnoreCase)) return true;
        return fileName.IndexOf("timedis", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>卸载时移除本程序自己的自启项与失效旧项</summary>
    public static void RemoveForUninstall()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key != null)
            {
                try { key.DeleteValue(ValueName, false); } catch { }
            }
        }
        catch { }
        DeleteRunValueIfSelf(LegacyValueName);
        DeleteStartupShortcutIfSelf(ShortcutName);
        DeleteStartupShortcutIfSelf(LegacyShortcutName);
        CleanupStaleEntries();
    }

    // 注册表

    private static string? ReadRunValue(string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            object? v = key?.GetValue(name);
            return v is string s ? Unquote(s) : null;
        }
        catch { return null; }
    }

    private static bool RunValuePointsToSelf(string name)
    {
        string? path = ReadRunValue(name);
        return path != null && path.Length > 0 && SamePath(path, CurrentExePath);
    }

    /// <summary>删除登录启动项，但仅当它指向当前 exe；指向另一版本时保留</summary>
    private static void DeleteRunValueIfSelf(string name)
    {
        try
        {
            if (!RunValuePointsToSelf(name)) return;
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            key?.DeleteValue(name, false);
        }
        catch { /* 忽略 */ }
    }

    // 启动文件夹快捷方式

    private static string ShortcutPath(string fileName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), fileName);

    /// <summary>启动目录里有快捷方式不等于自启有效：必须确认它指向当前 exe</summary>
    private static bool ShortcutPointsToSelf(string path)
    {
        if (!File.Exists(path)) return false;
        string target = ReadShortcutTarget(path);
        if (target.Length == 0) return false;
        bool same = SamePath(target, CurrentExePath);
        if (!same) ConfigStore.Log("启动文件夹里的快捷方式指向其他程序（" + target + "），未算作本程序自启");
        return same;
    }

    /// <summary>读快捷方式目标；读不到时返回空串（不再按“存在即有效”误判）</summary>
    private static string ReadShortcutTarget(string path)
    {
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return "";
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(path);
            string target = (string)shortcut.TargetPath;
            return target ?? "";
        }
        catch (Exception ex)
        {
            ConfigStore.Log("读取启动快捷方式失败：" + ex.Message);
            return "";
        }
    }

    private static void CreateStartupShortcut(string exe)
    {
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(ShortcutPath(ShortcutName));
            shortcut.TargetPath = exe;
            shortcut.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
            shortcut.Save();
        }
        catch (Exception)
        {
            // COM 不可用（极少数精简系统）时放弃，不抛异常影响主流程
        }
    }

    /// <summary>删除快捷方式，仅当它指向当前 exe；指向另一版本时保留</summary>
    private static void DeleteStartupShortcutIfSelf(string fileName)
    {
        try
        {
            string p = ShortcutPath(fileName);
            if (!File.Exists(p)) return;
            if (!ShortcutPointsToSelf(p)) return;
            File.Delete(p);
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
