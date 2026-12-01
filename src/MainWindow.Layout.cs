using System;
using System.Drawing;
using System.Windows.Forms;

namespace VoicePrompt
{
    internal sealed partial class MainWindow : Form
    {
        private readonly TabControl tabs = new PaperTabs();
        private readonly TabPage activity = new TabPage("本次结果");
        private readonly TabPage setup = new TabPage("设置");
        private readonly Label status = new Label();
        private readonly Label modelState = new Label();
        private readonly TextBox original = TextArea(false);
        private readonly TextBox result = TextArea(true);
        private readonly TextBox keyBox = new TextBox { UseSystemPasswordChar = true };
        private readonly ComboBox providerBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        private readonly Label keyLabel = Caption("");
        private readonly ComboBox modelBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, DropDownHeight = 225 };
        private readonly Label catalogState = Caption("");
        private readonly Button fetchModels = new Button();
        private readonly TextBox rules = TextArea(false);
        private readonly TextBox shortcut = new TextBox { ReadOnly = true, ShortcutsEnabled = false };
        private readonly Label shortcutLabel = Caption("录音快捷键");
        private readonly Button download = new Button();
        private readonly Button retrySpeech = new Button();
        private readonly Button retryRewrite = new Button();
        private readonly Button pasteOriginal = new Button();
        private readonly Button copyOriginal = new Button();
        private readonly Button copyResult = new Button();
        private readonly Button cancel = new Button();
        private readonly Button save = new Button();
        private readonly CheckBox startAtLogon = new CheckBox { Text = "开机自启动", AutoSize = true, AutoCheck = false };
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly StatusPopup popup = new StatusPopup();
        private ToolStripMenuItem trayCancel;
        private ToolStripMenuItem trayCopy;
        private uint draftModifiers;
        private uint draftKey;

        private void BuildLayout()
        {
            SuspendLayout();
            Text = "语音提示词助手";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
            Font = PaperTheme.UiFont;
            ForeColor = PaperTheme.Ink;
            BackColor = PaperTheme.Paper;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(704, 552);
            MinimumSize = new Size(620, 555);
            StartPosition = FormStartPosition.CenterScreen;
            tabs.Dock = DockStyle.Fill;
            tabs.TabPages.Add(activity);
            tabs.TabPages.Add(historyPage);
            tabs.TabPages.Add(setup);
            var aboutPage = new TabPage("关于");
            tabs.TabPages.Add(aboutPage);
            foreach (TabPage page in tabs.TabPages)
            {
                page.UseVisualStyleBackColor = false;
                page.BackColor = PaperTheme.Paper;
                page.ForeColor = PaperTheme.Ink;
            }
            Controls.Add(tabs);
            BuildResultPage();
            BuildHistoryPage();
            var form = Grid(setup);
            var recordingTitle = Caption("本机录音");
            recordingTitle.Font = PaperTheme.HeadingFont;
            recordingTitle.ForeColor = PaperTheme.Ink;
            FullRow(form, recordingTitle, 39);
            var modelActions = Buttons();
            AddButton(modelActions, download, "准备语音模型", async delegate { await PrepareModel(); });
            modelState.AutoSize = true;
            modelState.Margin = new Padding(8, 9, 3, 0);
            modelActions.Controls.Add(modelState);
            SettingRow(form, Caption("语音模型"), modelActions);
            SettingRow(form, Caption("录音快捷键"), shortcut, shortcutLabel);
            shortcut.KeyDown += CaptureShortcut;

            var serviceTitle = Caption("文字整理");
            serviceTitle.Font = PaperTheme.HeadingFont;
            serviceTitle.ForeColor = PaperTheme.Ink;
            FullRow(form, serviceTitle, 41);
            providerBox.Items.AddRange(new object[] { TextProvider.OpenAI, TextProvider.DeepSeek });
            providerBox.SelectedIndexChanged += delegate { ChangeProvider(); };
            SettingRow(form, Caption("服务商"), providerBox);
            SettingRow(form, keyLabel, keyBox);
            modelBox.SelectionChangeCommitted += delegate { CommitModelSelection(); };
            fetchModels.Text = "获取账号模型";
            PaperTheme.StyleButton(fetchModels);
            fetchModels.Click += async delegate { await FetchModels(); };
            SettingRow(form, Caption("文本模型"), modelBox, fetchModels);
            FullRow(form, catalogState, 32);
            FullRow(form, Caption("密钥留空时只做本地转写。整理时会把原文和规则发给所选服务商。"), 29);
            keyBox.TextChanged += delegate { ShowBuiltInModels(); };
            foreach (var box in new[] { keyBox, shortcut, rules })
            {
                box.BackColor = PaperTheme.Field;
                box.ForeColor = PaperTheme.Ink;
                box.BorderStyle = BorderStyle.FixedSingle;
            }
            foreach (var choice in new[] { providerBox, modelBox })
            {
                choice.BackColor = PaperTheme.Field;
                choice.ForeColor = PaperTheme.Ink;
                choice.FlatStyle = FlatStyle.Flat;
            }
            FullRow(form, Caption("提示词整理规则"), 27);
            FullRow(form, rules, -100);
            var settingsActions = Buttons();
            AddButton(settingsActions, save, "保存设置", delegate { SaveSettings(); });
            PaperTheme.StyleButton(save, true);
            var hide = new Button();
            AddButton(settingsActions, hide, "收起到托盘", delegate { Hide(); });
            startAtLogon.Anchor = AnchorStyles.Left;
            startAtLogon.Margin = new Padding(12, 3, 3, 3);
            startAtLogon.Click += delegate { ToggleStartup(); };
            settingsActions.Controls.Add(startAtLogon);
            AutoRow(form, settingsActions);
            var about = Grid(aboutPage);
            var aboutTitle = Caption("语音提示词助手");
            aboutTitle.Font = PaperTheme.HeadingFont;
            aboutTitle.ForeColor = PaperTheme.Ink;
            FullRow(about, aboutTitle, 54);
            FullRow(about, Caption("作者  " + Program.Author), 40);
            FullRow(about, Caption("本地转写使用 sherpa-onnx 和 SenseVoice Small。"), 40);
            FullRow(about, Caption("软件免费使用。文字整理的 API 费用由使用者承担。"), 40);

            var menu = new ContextMenuStrip();
            menu.Items.Add("打开主窗口", null, delegate { OpenWindow(); });
            trayCopy = (ToolStripMenuItem)menu.Items.Add("复制本次结果", null,
                delegate { CopyText(result.TextLength == 0 ? original.Text : result.Text); });
            trayCancel = (ToolStripMenuItem)menu.Items.Add("取消本次操作", null, delegate { CancelCurrent(); });
            menu.Items.Add("退出", null, delegate { RequestExit(); });
            tray.Icon = Icon;
            tray.Text = Text;
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenWindow(); };
            tray.Visible = true;
            ResumeLayout(true);
        }
        private static TableLayoutPanel Grid(TabPage page)
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(24, 12, 24, 12),
                BackColor = PaperTheme.Paper, AutoScroll = true };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.Controls.Add(grid);
            return grid;
        }
        private static void FullRow(TableLayoutPanel grid, Control control, int height)
        {
            grid.RowStyles.Add(new RowStyle(height > 0 ? SizeType.Absolute : SizeType.Percent, Math.Abs(height)));
            int row = grid.RowCount++;
            control.Dock = DockStyle.Fill;
            grid.Controls.Add(control, 0, row);
        }
        private static void AutoRow(TableLayoutPanel grid, Control control)
        {
            control.AutoSize = true;
            FullRow(grid, control, 1);
            grid.RowStyles[grid.RowCount - 1].SizeType = SizeType.AutoSize;
        }
        private static void SettingRow(TableLayoutPanel grid, Label label, Control field, Control trailing = null)
        {
            var row = new TableLayoutPanel { ColumnCount = trailing == null ? 2 : 3,
                RowCount = 1, Margin = Padding.Empty, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            field.Margin = new Padding(3, 4, 3, 4);
            var flow = field as FlowLayoutPanel;
            if (flow != null) { flow.AutoSize = true; flow.AutoSizeMode = AutoSizeMode.GrowAndShrink; }
            row.Controls.Add(label, 0, 0);
            row.Controls.Add(field, 1, 0);
            if (trailing != null)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                trailing.AutoSize = true;
                trailing.Anchor = AnchorStyles.Right;
                trailing.Margin = new Padding(8, 4, 3, 4);
                row.Controls.Add(trailing, 2, 0);
            }
            AutoRow(grid, row);
            if (field is ComboBox)
                row.MinimumSize = new Size(0, field.PreferredSize.Height + field.Margin.Vertical + 4);
        }
        private static Label Caption(string text)
        {
            return new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft, ForeColor = PaperTheme.Muted };
        }
        private static TextBox TextArea(bool readOnly)
        {
            return new TextBox { Multiline = true, ReadOnly = readOnly, ScrollBars = ScrollBars.Vertical,
                BackColor = PaperTheme.Field, ForeColor = PaperTheme.Ink };
        }
        private static FlowLayoutPanel Buttons() { return new FlowLayoutPanel { WrapContents = false }; }
        private static void AddButton(FlowLayoutPanel panel, Button button, string label, EventHandler action)
        {
            button.Text = label;
            PaperTheme.StyleButton(button);
            button.Click += action;
            panel.Controls.Add(button);
        }
        private static string KeyName(uint mods, uint key)
        {
            string name = ((Keys)key).ToString();
            return ((mods & 2) != 0 ? "Ctrl + " : "") + ((mods & 1) != 0 ? "Alt + " : "")
                + ((mods & 4) != 0 ? "Shift + " : "") + (key == 32 ? "Space" : name);
        }
        private void CaptureShortcut(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.ShiftKey) return;
            uint mods = (uint)((e.Control ? 2 : 0) | (e.Alt ? 1 : 0) | (e.Shift ? 4 : 0));
            if (mods == 0) return;
            draftModifiers = mods;
            draftKey = (uint)e.KeyCode;
            shortcut.Text = KeyName(mods, draftKey);
            UpdateShortcutLabel();
        }
    }
}
