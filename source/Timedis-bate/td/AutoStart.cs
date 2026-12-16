using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Timedis;

/// <summary>开机自启：优先用户级注册表 Run 键（无需管理员权限）…</summary>
public static class AutoStart
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // 旧版本用的公共名字，保留只做「兼容升级 + 按路径认领」，不再用于新建
    private const string LegacyValueName = "TimedisClock";
    private const string LegacyShortcutName = "TimedisClock.lnk";
    // 产品级固定名称：同目录下不同框架变体共用一条自启项，避免重复注册
    private const string ProductValueName = "Timedis-bate_autostart";
    private const string ProductShortcutName = "Timedis-bate.lnk";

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

    /// <summary>判断自启当前是否生效：只要本产品任意一条 Run 项或启动快捷方式指向本目录的 Timedis-bate 程序即可</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            if (key != null)
            {
                foreach (string name in key.GetValueNames())
                {
                    if (!IsOurRunName(name)) continue;
                    if (RunValuePointsToProduct(name)) return true;
                }
            }
        }
        catch { }
        try
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (Directory.Exists(dir))
            {
                foreach (string path in Directory.GetFiles(dir, "*.lnk"))
                {
                    string fileName = Path.GetFileName(path);
                    if (!IsOurShortcutName(fileName)) continue;
                    if (ShortcutPointsToProduct(path)) return true;
                }
            }
        }
        catch { }
        return false;
    }

    public static void SetEnabled(bool enable)
    {
        string exe = CurrentExePath;
        CleanupStaleEntries();
        if (enable)
        {
            bool wroteRun = false;
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
                if (key != null)
                {
                    key.SetValue(ProductValueName, "\"" + exe + "\"");
                    wroteRun = true;
                }
            }
            catch { /* 注册表被组策略限制 → 降级启动文件夹快捷方式 */ }

            RemoveLegacyRunEntries();
            RemoveLegacyShortcutEntries();
            DeleteShortcutFile(ProductShortcutName);
            if (!wroteRun) CreateStartupShortcut(exe);
            return;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            key?.DeleteValue(ProductValueName, false);
        }
        catch { /* 忽略 */ }
        RemoveLegacyRunEntries();
        DeleteShortcutFile(ProductShortcutName);
        RemoveLegacyShortcutEntries();
        CleanupStaleEntries();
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
        if (string.Equals(name, ProductValueName, StringComparison.OrdinalIgnoreCase)) return true;
        const string suffix = "_autostart";
        if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return false;
        string prefix = name.Substring(0, name.Length - suffix.Length);
        return prefix.Equals("timedis2", StringComparison.OrdinalIgnoreCase)
            || prefix.Equals("timedis-bate", StringComparison.OrdinalIgnoreCase)
            || prefix.StartsWith("timedis-bate v", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLegacyRunName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (string.Equals(name, LegacyValueName, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, ProductValueName, StringComparison.OrdinalIgnoreCase)) return false;
        return IsOurRunName(name);
    }

    private static bool IsOurShortcutName(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return false;
        if (string.Equals(fileName, LegacyShortcutName, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(fileName, ProductShortcutName, StringComparison.OrdinalIgnoreCase)) return true;
        if (!fileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
        string prefix = Path.GetFileNameWithoutExtension(fileName);
        return prefix.Equals("timedis2", StringComparison.OrdinalIgnoreCase)
            || prefix.Equals("timedis-bate", StringComparison.OrdinalIgnoreCase)
            || prefix.StartsWith("timedis-bate v", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>卸载时移除本产品所有自启项（含旧 exe 名变体），不触碰另一产品</summary>
    public static void RemoveForUninstall()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key != null)
            {
                try { key.DeleteValue(ProductValueName, false); } catch { }
                foreach (string name in key.GetValueNames())
                {
                    if (!IsLegacyRunName(name)) continue;
                    string? target = ReadRunValue(name);
                    if (target != null && target.Length > 0 && File.Exists(target) && !IsProductExeInCurrentDir(target)) continue;
                    try { key.DeleteValue(name, false); } catch { }
                }
            }
        }
        catch { }
        RemoveLegacyRunEntries();
        DeleteShortcutFile(ProductShortcutName);
        RemoveLegacyShortcutEntries();
        CleanupStaleEntries();
    }

    private static void RemoveLegacyRunEntries()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key == null) return;
            foreach (string name in key.GetValueNames())
            {
                if (!IsLegacyRunName(name)) continue;
                if (!RunValuePointsToProduct(name)) continue;
                try { key.DeleteValue(name, false); } catch { }
            }
        }
        catch { }
    }

    private static void RemoveLegacyShortcutEntries()
    {
        try
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (!Directory.Exists(dir)) return;
            foreach (string path in Directory.GetFiles(dir, "*.lnk"))
            {
                string fileName = Path.GetFileName(path);
                if (string.Equals(fileName, ProductShortcutName, StringComparison.OrdinalIgnoreCase)) continue;
                if (!IsOurShortcutName(fileName)) continue;
                if (!ShortcutPointsToProduct(path)) continue;
                try { File.Delete(path); } catch { }
            }
        }
        catch { }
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

    private static bool RunValuePointsToProduct(string name)
    {
        string? path = ReadRunValue(name);
        return path != null && path.Length > 0 && File.Exists(path) && IsProductExeInCurrentDir(path);
    }

    // 启动文件夹快捷方式

    private static string ShortcutPath(string fileName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), fileName);

    /// <summary>启动目录里有快捷方式不等于自启有效：必须确认它指向本产品的当前目录 exe</summary>
    private static bool ShortcutPointsToProduct(string path)
    {
        if (!File.Exists(path)) return false;
        string target = ReadShortcutTarget(path);
        return target.Length > 0 && File.Exists(target) && IsProductExeInCurrentDir(target);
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
            dynamic shortcut = shell.CreateShortcut(ShortcutPath(ProductShortcutName));
            shortcut.TargetPath = exe;
            shortcut.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
            shortcut.Save();
        }
        catch (Exception)
        {
            // COM 不可用（极少数精简系统）时放弃，不抛异常影响主流程
        }
    }

    private static void DeleteShortcutFile(string fileName)
    {
        try
        {
            string p = ShortcutPath(fileName);
            if (File.Exists(p)) File.Delete(p);
        }
        catch { /* 忽略 */ }
    }

    /// <summary>是否为本产品在当前目录下的正式 exe（内部 timedis2.exe 或发行命名 timedis-bate V*.exe）</summary>
    private static bool IsProductExeInCurrentDir(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            string self = Path.GetFullPath(CurrentExePath);
            string? targetDir = Path.GetDirectoryName(full);
            string? selfDir = Path.GetDirectoryName(self);
            if (!string.Equals(targetDir?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                                selfDir?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                                StringComparison.OrdinalIgnoreCase))
                return false;
            string fileName = Path.GetFileName(full);
            return fileName.Equals("timedis2.exe", StringComparison.OrdinalIgnoreCase)
                || (fileName.StartsWith("timedis-bate v", StringComparison.OrdinalIgnoreCase)
                    && fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    private static string Unquote(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"') return s.Substring(1, s.Length - 2);
        return s;
    }
}