using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace VoicePrompt
{
    internal static class StartupRegistration
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string EntryName = "语音提示词助手";

        private static string Command
        {
            get { return "\"" + Application.ExecutablePath + "\" " + Program.StartupArgument; }
        }

        internal static bool IsEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                return key != null && String.Equals(key.GetValue(EntryName) as string,
                    Command, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                string command = Command;
                if (command.Length > 260)
                    throw new InvalidOperationException("程序路径过长，请将程序放到较短的路径后再开启。");
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                    key.SetValue(EntryName, command, RegistryValueKind.String);
            }
            else
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null) key.DeleteValue(EntryName, false);
            }
        }
    }
}
