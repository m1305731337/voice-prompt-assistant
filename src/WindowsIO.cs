using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace VoicePrompt
{
    // MCI uses the system waveform input and discards unsaved audio when closed.
    internal sealed class WinAudioRecorder : IDisposable
    {
        private string alias;
        private string outputPath;

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern uint mciSendString(string command, StringBuilder reply, int capacity, IntPtr callback);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern bool mciGetErrorString(uint code, StringBuilder description, int capacity);

        private static void Run(string command)
        {
            uint error = mciSendString(command, null, 0, IntPtr.Zero);
            if (error == 0) return;
            var description = new StringBuilder(256);
            mciGetErrorString(error, description, description.Capacity);
            throw new InvalidOperationException("录音设备出错（" + error + "）：" + description);
        }

        public void Start(string wavPath)
        {
            if (alias != null) throw new InvalidOperationException("已经在录音。");
            string path = Path.GetFullPath(wavPath);
            if (File.Exists(path)) throw new IOException("录音文件已经存在。");
            string device = "vp" + Guid.NewGuid().ToString("N");
            Run("open new type waveaudio alias " + device);
            alias = device;
            try
            {
                Run("set " + device + " format tag pcm channels 1 samplespersec 16000 bitspersample 16 alignment 2 bytespersec 32000");
                Run("record " + device);
                outputPath = path;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Stop()
        {
            if (alias == null) return;
            try
            {
                Run("stop " + alias + " wait");
                Run("save " + alias + " \"" + outputPath + "\" wait");
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            if (alias == null) return;
            mciSendString("close " + alias + " wait", null, 0, IntPtr.Zero);
            alias = null;
            outputPath = null;
        }
    }

    internal static class WindowsIO
    {
        [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
        public static extern IntPtr ForegroundWindow();

        [DllImport("user32.dll", EntryPoint = "GetClipboardSequenceNumber")]
        public static extern uint ClipboardVersion();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        public static bool Register(IntPtr hwnd, int id, uint modifiers, uint key)
        {
            return RegisterHotKey(hwnd, id, modifiers | 0x4000U, key); // MOD_NOREPEAT
        }

        public static void Unregister(IntPtr hwnd, int id)
        {
            UnregisterHotKey(hwnd, id);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int size, flags;
            public IntPtr active, focus, capture, menuOwner, moveSize, caret;
            public int left, top, right, bottom;
        }

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowStyle(IntPtr hwnd, int index);
        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam, string lParam,
            uint flags, uint timeout, out IntPtr result);

        private static IntPtr CurrentFocus(IntPtr window)
        {
            if (window == IntPtr.Zero || ForegroundWindow() != window) return IntPtr.Zero;
            uint pid;
            uint thread = GetWindowThreadProcessId(window, out pid);
            var info = new GuiThreadInfo { size = Marshal.SizeOf(typeof(GuiThreadInfo)) };
            if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || info.menuOwner != IntPtr.Zero ||
                info.focus == IntPtr.Zero || GetAncestor(info.focus, 2) != window || !IsWindowEnabled(info.focus))
                return IntPtr.Zero;
            return info.focus;
        }

        private static bool IsNativeEdit(IntPtr hwnd)
        {
            var name = new StringBuilder(256);
            GetClassName(hwnd, name, name.Capacity);
            string type = name.ToString();
            return type.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                type.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
                type.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase) ||
                type.StartsWith("WindowsForms10.RichEdit", StringComparison.OrdinalIgnoreCase);
        }

        // Browser/Electron fields often have no individual HWND. Check writable focus,
        // without reading the field value, selection text or surrounding conversation.
        private static bool IsEditableFocus()
        {
            try
            {
                AutomationElement element = AutomationElement.FocusedElement;
                if (element == null || !element.Current.IsEnabled || !element.Current.HasKeyboardFocus)
                    return false;
                ControlType type = element.Current.ControlType;
                if (type != ControlType.Edit && type != ControlType.Document && type != ControlType.ComboBox)
                    return false;
                object pattern;
                if (element.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                    return !((ValuePattern)pattern).Current.IsReadOnly;
                if (element.TryGetCurrentPattern(TextPattern.Pattern, out pattern))
                {
                    var selections = ((TextPattern)pattern).GetSelection();
                    if (selections.Length > 0)
                    {
                        object readOnly = selections[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute);
                        if (readOnly is bool) return !(bool)readOnly;
                    }
                }
                return type == ControlType.Edit;
            }
            catch (ElementNotAvailableException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (COMException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        private static bool PasteKeysReleased()
        {
            return GetAsyncKeyState(0x10) >= 0 && GetAsyncKeyState(0x11) >= 0 &&
                GetAsyncKeyState(0x12) >= 0 && GetAsyncKeyState(0x5B) >= 0 &&
                GetAsyncKeyState(0x5C) >= 0 && GetAsyncKeyState(0x56) >= 0;
        }

        // A fast transcription can finish before the user releases the stop shortcut.
        public static async Task<bool> PasteWhenReadyAsync(IntPtr target, string text, uint triggerKey,
            uint clipboardVersion, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (target == IntPtr.Zero || String.IsNullOrEmpty(text)) return false;
            var elapsed = Stopwatch.StartNew();
            while (elapsed.ElapsedMilliseconds < 1500)
            {
                token.ThrowIfCancellationRequested();
                if (ForegroundWindow() != target) return false;
                if (GetAsyncKeyState((int)triggerKey) >= 0 && PasteKeysReleased())
                    return TryPaste(target, text, clipboardVersion);
                await Task.Delay(20, token);
            }
            return false;
        }

        // INPUT's union is 32 bytes on x64; including MOUSEINPUT makes the
        // layout correct on both architectures even though only keys are sent.
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput { public int x, y; public uint data, flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput { public ushort key, scan; public uint flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MouseInput mouse;
            [FieldOffset(0)] public KeyboardInput keyboard;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public uint type; public InputUnion data; }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] events, int size);

        private static Input Key(ushort code, bool release)
        {
            var input = new Input { type = 1 };
            input.data.keyboard.key = code;
            input.data.keyboard.flags = release ? 2U : 0U;
            return input;
        }

        public static bool TryPaste(IntPtr originalWindow, string text)
        {
            return TryPaste(originalWindow, text, ClipboardVersion());
        }

        public static bool TryPaste(IntPtr originalWindow, string text, uint clipboardVersionAtStart)
        {
            if (String.IsNullOrEmpty(text)) return false;
            IntPtr focus = CurrentFocus(originalWindow);
            if (focus == IntPtr.Zero) return false;
            string multiline = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
            if (IsNativeEdit(focus))
            {
                if ((GetWindowStyle(focus, -16) & 0x800) != 0 || CurrentFocus(originalWindow) != focus)
                    return false; // ES_READONLY
                IntPtr result;
                // EM_REPLACESEL is targeted, participates in undo and leaves the clipboard intact.
                return SendMessageTimeout(focus, 0x00C2, new IntPtr(1), multiline, 2, 500, out result) != IntPtr.Zero;
            }

            if (!IsEditableFocus() || !PasteKeysReleased() || CurrentFocus(originalWindow) != focus) return false;
            uint writtenVersion;
            if (!WriteClipboard(multiline, clipboardVersionAtStart, out writtenVersion)) return false;
            if (CurrentFocus(originalWindow) != focus || !PasteKeysReleased() || ClipboardVersion() != writtenVersion)
                return false;
            var events = new[] { Key(0x11, false), Key(0x56, false), Key(0x56, true), Key(0x11, true) };
            return SendInput((uint)events.Length, events, Marshal.SizeOf(typeof(Input))) == events.Length;
        }

        [DllImport("user32.dll")]
        private static extern bool OpenClipboard(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool CloseClipboard();
        [DllImport("user32.dll")]
        private static extern bool EmptyClipboard();
        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")]
        private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalFree(IntPtr memory);

        // Keep the owner window alive for eager CF_UNICODETEXT data. Changes made
        // by another application after the paste gesture win under the lock.
        private static NativeWindow clipboardOwner;
        private static bool WriteClipboard(string text, uint? expectedVersion, out uint writtenVersion)
        {
            writtenVersion = 0;
            if (String.IsNullOrEmpty(text) || text.IndexOf('\0') >= 0) return false;
            if (clipboardOwner == null)
            {
                var owner = new NativeWindow();
                try { owner.CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); } // HWND_MESSAGE
                catch (Win32Exception) { return false; }
                clipboardOwner = owner;
            }
            byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
            IntPtr memory = GlobalAlloc(2, new UIntPtr((uint)bytes.Length)); // GMEM_MOVEABLE
            if (memory == IntPtr.Zero) return false;
            try
            {
                IntPtr target = GlobalLock(memory);
                if (target == IntPtr.Zero) return false;
                try { Marshal.Copy(bytes, 0, target, bytes.Length); }
                finally { GlobalUnlock(memory); }
                if (!OpenClipboard(clipboardOwner.Handle)) return false;
                try
                {
                    if (expectedVersion.HasValue && ClipboardVersion() != expectedVersion.Value) return false;
                    if (!EmptyClipboard() || SetClipboardData(13, memory) == IntPtr.Zero) return false;
                    memory = IntPtr.Zero; // Clipboard owns the allocated block.
                }
                finally { CloseClipboard(); }
            }
            finally { if (memory != IntPtr.Zero) GlobalFree(memory); }
            // Closing can synthesize additional text formats and advance the sequence.
            writtenVersion = ClipboardVersion();
            return GetClipboardOwner() == clipboardOwner.Handle;
        }

        public static bool TryCopy(string text)
        {
            uint version;
            return WriteClipboard(text, null, out version);
        }
    }
}
