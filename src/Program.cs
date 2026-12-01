using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyTitle("语音提示词助手")]
[assembly: System.Reflection.AssemblyProduct("语音提示词助手")]
[assembly: System.Reflection.AssemblyCompany(VoicePrompt.Program.Author)]

namespace VoicePrompt
{
    internal static class Program
    {
        internal const string Author = "FiveCats-Mo";
        internal const string StartupArgument = "--startup";
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();
        internal static readonly uint ShowMessage = RegisterWindowMessage("VoicePromptAssistant.Show.09cfad49");

        [STAThread]
        private static void Main(string[] args)
        {
            bool startInTray = Array.Exists(args, arg => String.Equals(arg, StartupArgument, StringComparison.OrdinalIgnoreCase));
            bool first;
            using (var singleton = new Mutex(true, @"Local\VoicePromptAssistant.09cfad49", out first))
            {
                if (!first)
                {
                    if (!startInTray && ShowMessage != 0) PostMessage(new IntPtr(0xffff), ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                SetProcessDPIAware();
                System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.SystemDefault;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var window = new MainWindow(startInTray))
                using (var context = new ApplicationContext())
                {
                    window.FormClosed += delegate { context.ExitThread(); };
                    if (!startInTray) window.Show();
                    Application.Run(context);
                }
            }
        }
    }
}
