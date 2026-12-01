using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace VoicePrompt
{
    internal sealed partial class MainWindow : Form
    {
        private const int HotkeyA = 0x5170;
        private const int HotkeyB = 0x5171;
        private const int HotkeyMessage = 0x0312;
        private enum Phase { Idle, Preparing, Recording, Transcribing, Rewriting, Pasting }
        private Phase phase;
        private UserSettings settings;
        private UserSettings draftSettings;
        private int activeHotkey;
        private CancellationTokenSource operation;
        private CancellationTokenSource catalogRequest;
        private bool manualCatalogRefresh;
        private WinAudioRecorder recorder;
        private string wavPath;
        private bool exiting;
        private bool closing;
        private readonly PromptHistory history = new PromptHistory();
        private List<PromptHistoryEntry> historyEntries = new List<PromptHistoryEntry>();
        private readonly List<PromptHistoryEntry> pendingHistory = new List<PromptHistoryEntry>();
        private Guid sessionId = Guid.NewGuid();
        private string savedOriginal;
        private string savedPrompt;
        private readonly string tempAudio = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "VoicePromptAssistant", "session-audio");

        internal MainWindow(bool startInTray)
        {
            BuildLayout();
            ReadStartupRegistration();
            tabs.SelectedIndexChanged += delegate { if (tabs.SelectedTab == setup) ReadStartupRegistration(); };
            try { historyEntries = history.Load(); RefreshHistoryView(historyEntries); }
            catch (Exception) { SetHistoryWarning("暂时无法读取历史记录，请检查本机用户目录。"); }
            string problem = null;
            try { settings = UserSettings.Load(); }
            catch (Exception e) { settings = new UserSettings(); problem = e.Message; }
            draftSettings = settings.Copy();
            providerBox.SelectedItem = settings.Provider;
            rules.Text = settings.Instructions;
            draftModifiers = settings.HotkeyModifiers;
            draftKey = settings.HotkeyKey;
            shortcut.Text = KeyName(draftModifiers, draftKey);
            // Only this instance owns this directory. Remove abandoned recordings after a crash.
            try
            {
                LocalSpeech.CleanupAbandonedAudio();
                Directory.CreateDirectory(tempAudio);
                foreach (var path in Directory.GetFiles(tempAudio, "take-*.wav")) File.Delete(path);
            }
            catch (Exception) { problem = "临时录音目录不可用，请检查 Windows 用户目录权限。"; }
            FormClosing += OnClosing;
            // Register against the form handle even when login starts the message loop without showing it.
            if (WindowsIO.Register(Handle, HotkeyA, draftModifiers, draftKey)) activeHotkey = HotkeyA;
            else problem = "快捷键已被占用，请在设置里换一个组合并保存。";
            if (problem != null || !LocalSpeech.IsReady || string.IsNullOrWhiteSpace(settings.ApiKey))
                tabs.SelectedTab = setup;
            Notice(problem ?? IdleHint(), problem != null && !startInTray);
            UpdateControls();
            if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                BeginInvoke(new Action(async delegate { await RefreshCatalogAsync(settings.Provider, settings.ApiKey, false); }));
        }
        private void ReadStartupRegistration()
        {
            try
            {
                startAtLogon.Checked = StartupRegistration.IsEnabled();
                startAtLogon.Enabled = true;
                startAtLogon.Text = "开机自启动";
            }
            catch (Exception)
            {
                startAtLogon.Checked = false;
                startAtLogon.Enabled = false;
                startAtLogon.Text = "开机自启动（无法读取）";
            }
        }
        private void ToggleStartup()
        {
            try
            {
                bool enable = !startAtLogon.Checked;
                StartupRegistration.SetEnabled(enable);
                startAtLogon.Checked = enable;
                Notice(enable ? "开机自启动已开启，下次登录 Windows 后在托盘运行。" : "开机自启动已关闭。", true);
            }
            catch (Exception e)
            {
                ReadStartupRegistration();
                Notice("更改开机自启动失败。" + e.Message, true);
            }
        }
        private string IdleHint()
        {
            if (activeHotkey == 0) return "请在设置中保存一个可用快捷键。";
            if (!LocalSpeech.IsReady) return "先在设置中准备本地语音模型。";
            return "按 " + KeyName(settings.HotkeyModifiers, settings.HotkeyKey)
                + " 开始录音，在目标窗口再按一次，完成后自动填入。";
        }
        private void OpenWindow()
        {
            if (exiting) return;
            if (!Visible && (original.TextLength > 0 || phase == Phase.Recording || phase == Phase.Transcribing))
                tabs.SelectedTab = activity;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }
        private void Notice(string message, bool overlay, bool sticky = false)
        {
            status.Text = message;
            // The shell tooltip has a short length limit on .NET Framework.
            string tip = Text + " · " + message;
            tray.Text = tip.Substring(0, Math.Min(tip.Length, 62));
            if (overlay && !exiting) popup.Display(message, sticky);
        }
        private void UpdateControls()
        {
            bool idle = phase == Phase.Idle;
            editHistory.Enabled = idle && historyList.SelectedItem != null;
            UpdateShortcutLabel();
            bool ready = LocalSpeech.IsReady;
            setup.Enabled = idle;
            download.Enabled = idle;
            download.Text = ready ? "校验语音模型" : "准备语音模型";
            modelState.Text = ready ? "本地模型已就绪" : "首次准备需下载引擎和中文模型";
            copyResult.Enabled = result.TextLength > 0;
            copyOriginal.Enabled = original.TextLength > 0;
            trayCopy.Enabled = copyResult.Enabled || copyOriginal.Enabled;
            original.Enabled = idle;
            pasteOriginal.Enabled = idle;
            retryRewrite.Enabled = idle && !string.IsNullOrWhiteSpace(original.Text) && !string.IsNullOrWhiteSpace(settings.ApiKey);
            retrySpeech.Enabled = idle && wavPath != null && File.Exists(wavPath);
            retrySpeech.Visible = retrySpeech.Enabled;
            cancel.Enabled = trayCancel.Enabled = !idle;
            cancel.Visible = cancel.Enabled;
        }
        private void UpdateShortcutLabel()
        {
            if (settings == null) return;
            if (draftModifiers != settings.HotkeyModifiers || draftKey != settings.HotkeyKey)
                shortcutLabel.Text = "保存设置后启用新组合";
            else if (activeHotkey == 0)
                shortcutLabel.Text = "未启用，请换一组键并保存";
            else
                shortcutLabel.Text = "已启用，点入后可更换";
        }
        private void DraftChanged(object sender, EventArgs e)
        {
            if (phase != Phase.Idle || settings == null) return;
            result.Clear();
            // Editing starts a text-based request; don't let a failed earlier WAV replace this draft.
            ClearAudio();
            bool hasText = !string.IsNullOrWhiteSpace(original.Text);
            if (!hasText) BeginHistorySession();
            string message = !hasText ? IdleHint() : string.IsNullOrWhiteSpace(settings.ApiKey)
                ? "原文已编辑，可复制原文。" : "原文已编辑，点“整理文本”生成提示词。";
            Notice(message, false);
            UpdateControls();
        }
        private void BeginHistorySession()
        {
            sessionId = Guid.NewGuid();
            savedOriginal = savedPrompt = null;
        }
        private void SaveCurrentToHistory()
        {
            string source = original.Text;
            string prompt = result.Text;
            bool changed = !string.IsNullOrWhiteSpace(source) && (source != savedOriginal || prompt != savedPrompt);
            if (!changed && pendingHistory.Count == 0) return;
            try
            {
                for (int i = pendingHistory.Count - 1; i >= 0; i--)
                {
                    var entry = pendingHistory[i];
                    var written = history.Save(entry.SessionId, entry.Original, entry.Prompt);
                    pendingHistory.RemoveAt(i);
                    if (pendingHistory.Count == 0) historyEntries = written;
                }
                if (changed) historyEntries = history.Save(sessionId, source, prompt);
                SetHistoryWarning(null);
            }
            catch (Exception)
            {
                if (changed)
                {
                    PromptHistory.Remember(pendingHistory, sessionId, source, prompt);
                    PromptHistory.Remember(historyEntries, sessionId, source, prompt);
                }
                SetHistoryWarning("部分记录暂存在本次会话，退出前可复制。请检查用户目录是否可写。");
            }
            savedOriginal = source;
            savedPrompt = prompt;
            RefreshHistoryView(historyEntries);
        }
        private void SaveSettings()
        {
            if (phase != Phase.Idle) return;
            if (string.IsNullOrWhiteSpace(modelBox.Text) || string.IsNullOrWhiteSpace(rules.Text))
            { Notice("请填写文本模型和整理规则。", true); return; }
            bool rebind = activeHotkey == 0 || draftModifiers != settings.HotkeyModifiers || draftKey != settings.HotkeyKey;
            int next = activeHotkey == HotkeyA ? HotkeyB : HotkeyA;
            if (rebind && !WindowsIO.Register(Handle, next, draftModifiers, draftKey))
            { Notice("这个快捷键已被占用，请换一个组合。", true); return; }
            try
            {
                RememberProviderFields();
                var updated = draftSettings.Copy();
                updated.Instructions = rules.Text.Trim();
                updated.HotkeyModifiers = draftModifiers;
                updated.HotkeyKey = draftKey;
                updated.Save();
                if (rebind)
                {
                    if (activeHotkey != 0) WindowsIO.Unregister(Handle, activeHotkey);
                    activeHotkey = next;
                }
                settings = updated;
                UpdateControls();
                Notice("设置已保存。" + IdleHint(), true);
            }
            catch (Exception e)
            {
                if (rebind) WindowsIO.Unregister(Handle, next);
                Notice("设置保存失败。" + e.Message, true);
            }
        }
        private void RememberProviderFields()
        {
            draftSettings.ApiKey = keyBox.Text.Trim();
            draftSettings.Model = modelBox.Text.Trim();
        }
        private void ChangeProvider()
        {
            if (draftSettings == null || providerBox.SelectedItem == null) return;
            var selected = (TextProvider)providerBox.SelectedItem;
            if (selected != draftSettings.Provider)
            {
                RememberProviderFields();
                draftSettings.Provider = selected;
            }
            keyLabel.Text = selected + " API key";
            modelBox.Text = draftSettings.Model;
            keyBox.Text = draftSettings.ApiKey;
            ShowBuiltInModels();
        }
        private void ShowBuiltInModels()
        {
            CancelCatalogRequest();
            ReplaceModelChoices(AccountModels.Suggestions(draftSettings.Provider));
            catalogState.Text = "可使用内置模型、获取账号模型或输入模型名。更换服务商或密钥后请点“保存设置”。";
        }
        private void CommitModelSelection()
        {
            string chosen = modelBox.SelectedItem as string;
            if (settings == null || string.IsNullOrWhiteSpace(chosen)) return;
            if (draftSettings.Provider != settings.Provider || string.IsNullOrWhiteSpace(settings.ApiKey) || keyBox.Text.Trim() != settings.ApiKey)
            {
                catalogState.Text = "已选择 " + chosen + "。请保存设置以应用本次更改。";
                return;
            }
            string previous = settings.Model;
            if (chosen == previous) return;
            try
            {
                settings.Model = chosen;
                settings.Save();
                catalogState.Text = "已保存模型 " + chosen + "，下次整理生效。";
            }
            catch (Exception e)
            {
                settings.Model = previous;
                modelBox.Text = previous;
                catalogState.Text = "模型保存失败。" + e.Message;
            }
        }
        private void ReplaceModelChoices(string[] models)
        {
            string current = modelBox.Text;
            modelBox.BeginUpdate();
            try
            {
                modelBox.Items.Clear();
                modelBox.Items.AddRange(models);
                modelBox.SelectedIndex = modelBox.Items.IndexOf(current);
                modelBox.Text = current;
            }
            finally { modelBox.EndUpdate(); }
        }
        private async Task FetchModels()
        {
            if (phase != Phase.Idle) return;
            if (manualCatalogRefresh)
            {
                CancelCatalogRequest();
                catalogState.Text = "已取消获取模型。";
                return;
            }
            string key = keyBox.Text.Trim();
            if (key.Length == 0)
            {
                catalogState.Text = "请先填入 " + draftSettings.Provider + " API key，再获取账号模型。";
                keyBox.Focus();
                return;
            }
            await RefreshCatalogAsync(draftSettings.Provider, key, true);
        }
        private void CancelCatalogRequest()
        {
            var active = catalogRequest;
            catalogRequest = null;
            manualCatalogRefresh = false;
            if (active != null) active.Cancel();
            fetchModels.Text = "获取账号模型";
        }
        private async Task RefreshCatalogAsync(TextProvider provider, string key, bool manual)
        {
            CancelCatalogRequest();
            using (var request = new CancellationTokenSource())
            {
                catalogRequest = request;
                manualCatalogRefresh = manual;
                if (manual) fetchModels.Text = "取消获取";
                catalogState.Text = "正在获取 " + provider + " 账号模型…";
                var token = request.Token;
                try
                {
                    string[] models = await Task.Run(() => AccountModels.ListAsync(provider, key, token), token);
                    if (exiting || catalogRequest != request) return;
                    ReplaceModelChoices(models);
                    if (models.Length == 0)
                        catalogState.Text = "本次列表未列出匹配的文本模型。可继续使用已保存的模型。";
                    else if (!modelBox.Items.Contains(modelBox.Text))
                        catalogState.Text = "已更新账号模型，保留当前填写的模型名。";
                    else
                        catalogState.Text = "已获取 " + models.Length + " 个候选文本模型。";
                }
                catch (Exception e)
                {
                    if (!exiting && catalogRequest == request)
                        catalogState.Text = "获取模型列表失败。" + e.Message;
                }
                finally
                {
                    if (catalogRequest == request)
                    {
                        catalogRequest = null;
                        manualCatalogRefresh = false;
                        if (!exiting) fetchModels.Text = "获取账号模型";
                    }
                }
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == HotkeyMessage && activeHotkey != 0 && m.WParam.ToInt32() == activeHotkey)
            { ToggleRecording(); return; }
            if (m.Msg != 0 && m.Msg == Program.ShowMessage) { OpenWindow(); return; }
            base.WndProc(ref m);
        }
        private async void ToggleRecording()
        {
            if (exiting) return;
            if (phase == Phase.Recording)
            {
                IntPtr target = WindowsIO.ForegroundWindow();
                if (target == Handle || target == popup.Handle) target = IntPtr.Zero;
                uint clipboardVersion = WindowsIO.ClipboardVersion();
                try { recorder.Stop(); }
                catch (Exception e) { DropRecording(); Notice("录音未完成。" + e.Message, true); return; }
                finally { if (recorder != null) { recorder.Dispose(); recorder = null; } }
                phase = Phase.Idle;
                await ProcessRecording(target, clipboardVersion);
                return;
            }
            if (phase != Phase.Idle) return;
            if (!LocalSpeech.IsReady)
            { Notice("请先从托盘打开设置，点击“准备语音模型”。", true); return; }
            SaveCurrentToHistory();
            var newFile = Path.Combine(tempAudio, "take-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                recorder = new WinAudioRecorder();
                recorder.Start(newFile);
                ClearAudio();
                wavPath = newFile;
                phase = Phase.Recording;
                BeginHistorySession();
                original.Clear();
                result.Clear();
                Notice("正在录音 · 在目标窗口再按 " + KeyName(settings.HotkeyModifiers, settings.HotkeyKey) + " 结束", true, true);
            }
            catch (Exception e)
            {
                if (recorder != null) { recorder.Dispose(); recorder = null; }
                TryDelete(newFile);
                Notice("无法开始录音。" + e.Message, true);
            }
            UpdateControls();
        }
        private void DropRecording()
        {
            if (recorder != null) { recorder.Dispose(); recorder = null; }
            ClearAudio();
            phase = Phase.Idle;
            UpdateControls();
        }
        private void CancelCurrent()
        {
            if (phase == Phase.Recording) { DropRecording(); Notice("已取消录音。", true); }
            else if (operation != null)
            {
                operation.Cancel();
                Notice("正在取消。", true);
            }
        }
        private async Task PrepareModel()
        {
            if (phase != Phase.Idle) return;
            tabs.SelectedTab = activity;
            await RunOperation(Phase.Preparing, async delegate(CancellationToken token)
            {
                Notice("正在准备本地语音模型…", false);
                var progress = new Progress<string>(s => { if (phase == Phase.Preparing && !token.IsCancellationRequested) Notice(s, false); });
                await LocalSpeech.PrepareAsync(progress, token);
                token.ThrowIfCancellationRequested();
                Notice("语音模型已就绪。" + IdleHint(), true);
                if (string.IsNullOrWhiteSpace(settings.ApiKey)) tabs.SelectedTab = setup;
            });
        }
        private async Task ProcessRecording(IntPtr target, uint clipboardVersion)
        {
            if (phase != Phase.Idle || wavPath == null) return;
            await RunOperation(Phase.Transcribing, async delegate(CancellationToken token)
            {
                Notice("正在本机转写…", true, true);
                var progress = new Progress<string>(text =>
                {
                    if (phase != Phase.Transcribing || operation == null || operation.Token != token || token.IsCancellationRequested) return;
                    original.Text = text;
                    original.SelectionStart = original.TextLength;
                    original.ScrollToCaret();
                });
                string transcript = await LocalSpeech.TranscribeAsync(wavPath, token, progress);
                token.ThrowIfCancellationRequested();
                ClearAudio();
                if (string.IsNullOrWhiteSpace(transcript))
                { Notice("没有识别到有效语音。", true); return; }
                original.Text = transcript.Trim();
                SaveCurrentToHistory();
                string textToInsert = original.Text;
                if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                {
                    phase = Phase.Rewriting;
                    UpdateControls();
                    textToInsert = await Rewrite(token);
                }
                token.ThrowIfCancellationRequested();
                phase = Phase.Pasting;
                bool pasted = target != IntPtr.Zero && await WindowsIO.PasteWhenReadyAsync(
                    target, textToInsert, settings.HotkeyKey, clipboardVersion, token);
                Notice(pasted ? "已填入。" : "结果已保留，可从托盘复制。", true);
            });
        }
        private async Task RetryRewrite()
        {
            if (phase != Phase.Idle || string.IsNullOrWhiteSpace(original.Text)) return;
            if (string.IsNullOrWhiteSpace(settings.ApiKey)) return;
            await RunOperation(Phase.Rewriting, async delegate(CancellationToken token)
            {
                SaveCurrentToHistory();
                await Rewrite(token);
                Notice("提示词已更新，可复制使用。", true);
            });
        }
        private async Task<string> Rewrite(CancellationToken token)
        {
            Notice("正在整理提示词…", true, true);
            string rewritten = await PromptService.RewriteAsync(original.Text, settings, token);
            token.ThrowIfCancellationRequested();
            result.Text = rewritten;
            SaveCurrentToHistory();
            return rewritten;
        }
        private async Task RunOperation(Phase next, Func<CancellationToken, Task> work)
        {
            phase = next;
            operation = new CancellationTokenSource();
            var token = operation.Token;
            UpdateControls();
            try { await work(token); }
            catch (OperationCanceledException) { Notice(token.IsCancellationRequested ? "操作已取消。" : "请求超时，可重试。", true); }
            catch (Exception e)
            {
                string message = phase == Phase.Rewriting ? "整理失败，原文已保留。"
                    : phase == Phase.Transcribing && original.TextLength > 0 ? "转写中断，已保留部分原文。" : "操作未完成。";
                Notice(token.IsCancellationRequested ? "操作已取消。" : message + e.Message, true);
            }
            finally
            {
                if (phase == Phase.Transcribing) SaveCurrentToHistory();
                if (phase == Phase.Transcribing && token.IsCancellationRequested) ClearAudio();
                operation.Dispose();
                operation = null;
                phase = Phase.Idle;
                UpdateControls();
                if (exiting) { closing = true; Close(); }
            }
        }
        private void CopyText(string text)
        {
            if (!string.IsNullOrEmpty(text))
                Notice(WindowsIO.TryCopy(text) ? "已复制。" : "剪贴板暂时无法使用，请重试。", true);
        }
        private static void TryDelete(string path)
        {
            if (path == null) return;
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        private void ClearAudio() { TryDelete(wavPath); wavPath = null; }
        private void RequestExit()
        {
            if (exiting) return;
            exiting = true;
            if (operation != null) { operation.Cancel(); return; }
            closing = true;
            Close();
        }
        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (!closing && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (phase == Phase.Idle) Notice("助手已收起到系统托盘。双击托盘图标可打开。", true);
                return;
            }
            exiting = true;
            SaveCurrentToHistory();
            CancelCatalogRequest();
            if (operation != null) operation.Cancel();
            if (activeHotkey != 0) WindowsIO.Unregister(Handle, activeHotkey);
            if (recorder != null) { recorder.Dispose(); recorder = null; }
            ClearAudio();
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            popup.Dispose();
        }
    }
}
