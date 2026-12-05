using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace UniversalVoiceTyping.App.Services
{
    public sealed class StartupService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "UniversalVoiceTyping";

        public bool IsEnabled()
        {
            try
            {
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    object? val = key?.GetValue(ValueName);
                    return val is string s && !string.IsNullOrWhiteSpace(s);
                }
            }
            catch
            {
                return false;
            }
        }

        public bool SetEnabled(bool enable, out string errorMessage)
        {
            try
            {
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true)
                    ?? Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                    {
                        errorMessage = "Unable to open Windows startup registry key.";
                        return false;
                    }

                    if (enable)
                    {
                        string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
                        if (string.IsNullOrWhiteSpace(exePath))
                        {
                            errorMessage = "Could not locate application executable path.";
                            return false;
                        }
                        key.SetValue(ValueName, $"\"{exePath}\" --minimized", RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(ValueName) != null)
                        {
                            key.DeleteValue(ValueName, false);
                        }
                    }

                    errorMessage = string.Empty;
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMessage = $"Failed to update Windows startup setting: {ex.Message}";
                return false;
            }
        }
    }
}
