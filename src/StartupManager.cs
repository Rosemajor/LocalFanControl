using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace LocalFanControl
{
    public static class StartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "LocalFanControl";

        public static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (key == null)
                    return false;
                string value = key.GetValue(ValueName) as string;
                return !string.IsNullOrEmpty(value) && value.IndexOf("--autostart", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        public static void SetEnabled(bool enabled, string executablePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey, true))
            {
                if (key == null)
                    throw new InvalidOperationException("无法打开当前用户的开机启动项。");
                if (enabled)
                {
                    if (string.IsNullOrEmpty(executablePath))
                        executablePath = Process.GetCurrentProcess().MainModule.FileName;
                    key.SetValue(ValueName, "\"" + executablePath + "\" --autostart", RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
