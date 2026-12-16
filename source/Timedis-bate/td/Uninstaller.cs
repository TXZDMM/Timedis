using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Timedis;

/// <summary>卸载：移除自启与 PATH，并在程序退出后删除程序文件与数据</summary>
internal static class Uninstaller
{
    public static void Start()
    {
        string exe = AutoStart.CurrentExePath;
        string dir = Path.GetDirectoryName(exe) ?? "";
        AutoStart.RemoveForUninstall();
        if (dir.Length > 0) RemoveFromUserPath(dir);
        ScheduleDelete(exe, dir);
    }

    private static void RemoveFromUserPath(string directory)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Environment", true);
            if (key == null) return;
            string path = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? "";
            string[] items = path.Split(';');
            var kept = new List<string>();
            bool changed = false;
            foreach (string raw in items)
            {
                string item = raw.Trim().Trim('"');
                if (item.Length == 0) continue;
                bool same;
                try
                {
                    same = string.Equals(Path.GetFullPath(item).TrimEnd('\\'),
                        Path.GetFullPath(directory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                }
                catch { same = false; }
                if (same) { changed = true; continue; }
                kept.Add(raw);
            }
            if (!changed) return;
            key.SetValue("Path", string.Join(";", kept.ToArray()), RegistryValueKind.ExpandString);
            BroadcastEnvironmentChange();
        }
        catch { }
    }

    private static void BroadcastEnvironmentChange()
    {
        try
        {
            IntPtr env = Marshal.StringToHGlobalUni("Environment");
            try { SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, env, 0x0002, 5000, out _); }
            finally { Marshal.FreeHGlobal(env); }
        }
        catch { }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeout, out IntPtr result);

    /// <summary>程序退出后用系统 PowerShell 删除 exe、配置和 data time 目录</summary>
    private static void ScheduleDelete(string exe, string dir)
    {
        string exeQ = exe.Replace("'", "''");
        string cfgQ = (exe + ".config").Replace("'", "''");
        string dirQ = dir.Replace("'", "''");
        var sb = new StringBuilder();
        sb.Append("Start-Sleep -Seconds 2; ");
        sb.Append("Remove-Item -LiteralPath '" + exeQ + "' -Force -ErrorAction SilentlyContinue; ");
        sb.Append("Remove-Item -LiteralPath '" + cfgQ + "' -Force -ErrorAction SilentlyContinue; ");
        sb.Append("$d = '" + dirQ + "'; ");
        sb.Append("if ($d -and (Test-Path -LiteralPath $d)) { ");
        sb.Append("Remove-Item -LiteralPath (Join-Path $d 'data time') -Recurse -Force -ErrorAction SilentlyContinue; ");
        sb.Append("Remove-Item -LiteralPath (Join-Path $d 'userdata') -Recurse -Force -ErrorAction SilentlyContinue; ");
        sb.Append("if ((Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue | Measure-Object).Count -eq 0) ");
        sb.Append("{ Remove-Item -LiteralPath $d -Force -ErrorAction SilentlyContinue } }");
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(sb.ToString()));
        Process.Start(new ProcessStartInfo("powershell.exe",
            "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
    }
}
