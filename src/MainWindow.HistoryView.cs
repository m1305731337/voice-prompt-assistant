using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace VoicePrompt
{
    internal sealed partial class MainWindow
    {
        private readonly TabPage historyPage = new TabPage("历史记录");
        private readonly Label historyHeading = Caption("");
        private readonly TextBox historySearch = new TextBox { AccessibleName = "搜索原文或提示词", Dock = DockStyle.Fill };
        private readonly Button clearHistorySearch = new Button { Text = "清除搜索", AutoSize = true, Enabled = false };
        private readonly ListBox historyList = new ListBox { IntegralHeight = false, FormattingEnabled = true, AccessibleName = "历史记录列表" };
        private readonly TextBox historyPrompt = TextArea(true);
        private readonly TextBox historyOriginal = TextArea(true);
        private readonly Button copyHistoryPrompt = new Button();
        private readonly Button copyHistoryOriginal = new Button();
        private readonly Button editHistory = new Button();
        private readonly Label historyCopyStatus = new Label { AutoSize = true, Margin = new Padding(8, 9, 3, 0) };
        private string historyWarning;

        private void BuildHistoryPage()
        {
            var grid = Grid(historyPage);
            var searchRow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
            searchRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var searchLabel = Caption(historySearch.AccessibleName);
            searchLabel.AutoSize = true;
            searchLabel.Anchor = AnchorStyles.Left;
            searchLabel.Margin = new Padding(0, 0, 10, 0);
            historySearch.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            historySearch.BackColor = PaperTheme.Field;
            historySearch.ForeColor = PaperTheme.Ink;
            historySearch.BorderStyle = BorderStyle.FixedSingle;
            clearHistorySearch.Anchor = AnchorStyles.Right;
            PaperTheme.StyleButton(clearHistorySearch);
            searchRow.Controls.Add(searchLabel, 0, 0);
            searchRow.Controls.Add(historySearch, 1, 0);
            searchRow.Controls.Add(clearHistorySearch, 2, 0);
            historySearch.TextChanged += delegate
            {
                clearHistorySearch.Enabled = historySearch.TextLength > 0;
                RefreshHistoryView(historyEntries);
            };
            clearHistorySearch.Click += delegate { historySearch.Clear(); historySearch.Focus(); };
            FullRow(grid, searchRow, 1);
            grid.RowStyles[0].SizeType = SizeType.AutoSize;
            FullRow(grid, historyHeading, 32);

            // Index and reading page share the available height independently.
            var spread = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            spread.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            spread.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
            spread.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 67));
            spread.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            historyList.Dock = DockStyle.Fill;
            historyList.Margin = new Padding(0, 0, 10, 0);
            historyList.BorderStyle = BorderStyle.None;
            historyList.BackColor = PaperTheme.Paper;
            historyList.ForeColor = PaperTheme.Ink;
            historyList.DrawMode = DrawMode.OwnerDrawFixed;
            historyList.Font = PaperTheme.UiFont;
            historyList.ItemHeight = 2 * historyList.Font.Height + 12;
            historyList.FontChanged += delegate { historyList.ItemHeight = 2 * historyList.Font.Height + 12; };
            historyList.Format += delegate(object sender, ListControlConvertEventArgs e)
            {
                var entry = (PromptHistoryEntry)e.ListItem;
                e.Value = entry.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + "    " + HistoryPreview(entry);
            };
            historyList.DrawItem += DrawHistoryRow;
            historyList.SelectedIndexChanged += HistorySelectionChanged;
            spread.Controls.Add(historyList, 0, 0);
            spread.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = PaperTheme.MarginLine, Margin = Padding.Empty }, 1, 0);
            var preview = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, Margin = new Padding(16, 0, 0, 0) };
            preview.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var promptTitle = Caption("整理后的提示词");
            promptTitle.Font = PaperTheme.HeadingFont;
            promptTitle.ForeColor = PaperTheme.Ink;
            FullRow(preview, promptTitle, Math.Max(36, promptTitle.PreferredHeight + 10));
            var rule = new Panel { BackColor = PaperTheme.Line, Margin = Padding.Empty };
            FullRow(preview, rule, 1);
            historyPrompt.Font = PaperTheme.BodyFont;
            historyPrompt.BackColor = PaperTheme.Paper;
            historyPrompt.ForeColor = PaperTheme.Ink;
            historyPrompt.BorderStyle = BorderStyle.None;
            historyPrompt.Margin = new Padding(3, 12, 0, 8);
            historyPrompt.AccessibleName = "整理后的提示词";
            FullRow(preview, historyPrompt, -62);
            FullRow(preview, new Panel { BackColor = PaperTheme.Line, Margin = Padding.Empty }, 1);
            var sourceTitle = Caption("原始转写");
            sourceTitle.ForeColor = PaperTheme.Accent;
            FullRow(preview, sourceTitle, Math.Max(30, sourceTitle.PreferredHeight + 8));
            historyOriginal.BackColor = PaperTheme.Paper;
            historyOriginal.ForeColor = PaperTheme.Muted;
            historyOriginal.BorderStyle = BorderStyle.None;
            historyOriginal.AccessibleName = "原始转写";
            FullRow(preview, historyOriginal, -38);
            spread.Controls.Add(preview, 2, 0);
            FullRow(grid, spread, -100);

            var footer = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            historyCopyStatus.Dock = DockStyle.Fill;
            historyCopyStatus.Margin = Padding.Empty;
            historyCopyStatus.TextAlign = ContentAlignment.MiddleLeft;
            historyCopyStatus.ForeColor = PaperTheme.Accent;
            footer.Controls.Add(historyCopyStatus, 0, 0);
            var actions = Buttons();
            actions.AutoSize = true;
            actions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            actions.Anchor = AnchorStyles.Right;
            actions.Margin = Padding.Empty;
            AddButton(actions, editHistory, "继续编辑", delegate { ContinueHistoryEditing(); });
            PaperTheme.StyleButton(editHistory, true);
            AddButton(actions, copyHistoryPrompt, "复制提示词", delegate { CopyHistoryText(historyPrompt.Text); });
            AddButton(actions, copyHistoryOriginal, "复制原文", delegate { CopyHistoryText(historyOriginal.Text); });
            footer.Controls.Add(actions, 1, 0);
            FullRow(grid, footer, Math.Max(50, actions.PreferredSize.Height + 12));
            SetHistoryWarning(null);
            HistorySelectionChanged(null, EventArgs.Empty);
        }

        private string HistoryPreview(PromptHistoryEntry entry)
        {
            string query = historySearch.Text.Trim();
            string text = string.IsNullOrEmpty(entry.Prompt) ? entry.Original : entry.Prompt;
            int match = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (match < 0)
            {
                text = entry.Original;
                match = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            }
            // In a narrow index, keep the match within the first few displayed characters.
            int start = Math.Max(0, match - 2);
            if (start > 0) text = "…" + text.Substring(start);
            if (text.Length > 80) text = text.Substring(0, 80) + "…";
            return text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }

        private void DrawHistoryRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= historyList.Items.Count) return;
            var entry = (PromptHistoryEntry)historyList.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool systemSelection = selected && SystemInformation.HighContrast;
            var fill = systemSelection ? SystemColors.Highlight : selected ? PaperTheme.Header : PaperTheme.Paper;
            using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, e.Bounds);
            int unit = Math.Max(1, (int)Math.Round(e.Graphics.DpiX / 96f));
            if (selected)
            {
                using (var mark = new SolidBrush(systemSelection ? SystemColors.HighlightText : PaperTheme.Accent))
                    e.Graphics.FillRectangle(mark, e.Bounds.Left, e.Bounds.Top, 3 * unit, e.Bounds.Height);
            }
            var lines = Rectangle.Inflate(e.Bounds, -8 * unit, -2 * unit);
            var dateLine = new Rectangle(lines.Left, lines.Top, lines.Width, lines.Height / 2);
            var excerptLine = new Rectangle(lines.Left, dateLine.Bottom, lines.Width, lines.Bottom - dateLine.Bottom);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, entry.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"), historyList.Font,
                dateLine, systemSelection ? SystemColors.HighlightText : PaperTheme.Muted, flags);
            TextRenderer.DrawText(e.Graphics, HistoryPreview(entry), historyList.Font,
                excerptLine, systemSelection ? SystemColors.HighlightText : PaperTheme.Ink, flags);
            e.DrawFocusRectangle();
        }

        private void RefreshHistoryView(IList<PromptHistoryEntry> entries)
        {
            var selection = tabs.SelectedTab == historyPage ? historyList.SelectedItem as PromptHistoryEntry : null;
            string query = historySearch.Text.Trim();
            int selectedIndex = 0;
            historyList.BeginUpdate();
            historyList.SelectedIndexChanged -= HistorySelectionChanged;
            try
            {
                historyList.Items.Clear();
                foreach (var entry in entries)
                {
                    if (entry.Original.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        entry.Prompt.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int index = historyList.Items.Add(entry);
                    if (selection != null && entry.Id == selection.Id) selectedIndex = index;
                }
                historyList.SelectedIndex = historyList.Items.Count == 0 ? -1 : selectedIndex;
            }
            finally
            {
                historyList.SelectedIndexChanged += HistorySelectionChanged;
                historyList.EndUpdate();
            }
            HistorySelectionChanged(null, EventArgs.Empty);
            SetHistoryWarning(historyWarning);
        }

        private void SetHistoryWarning(string message)
        {
            historyWarning = message;
            historyHeading.ForeColor = string.IsNullOrEmpty(message) ? PaperTheme.Muted : PaperTheme.Accent;
            if (!string.IsNullOrEmpty(message)) historyHeading.Text = message;
            else if (historySearch.Text.Trim().Length != 0)
                historyHeading.Text = historyList.Items.Count == 0 ? "没有找到匹配的记录。" : "找到 " + historyList.Items.Count + " 条记录";
            else historyHeading.Text = historyList.Items.Count == 0 ? "还没有历史记录。" : "最近保存（共 " + historyList.Items.Count + " 条）";
        }

        private void HistorySelectionChanged(object sender, EventArgs e)
        {
            var entry = historyList.SelectedItem as PromptHistoryEntry;
            historyPrompt.Text = entry == null ? "" : entry.Prompt;
            historyOriginal.Text = entry == null ? "" : entry.Original;
            copyHistoryPrompt.Enabled = historyPrompt.TextLength != 0;
            copyHistoryOriginal.Enabled = historyOriginal.TextLength != 0;
            editHistory.Enabled = entry != null && phase == Phase.Idle;
            historyCopyStatus.Text = "";
        }

        private void ContinueHistoryEditing()
        {
            var entry = historyList.SelectedItem as PromptHistoryEntry;
            if (entry == null || phase != Phase.Idle || exiting) return;
            if (File.Exists(wavPath))
            {
                string previousWav = wavPath;
                var choice = MessageBox.Show(this, "本次录音仍可重试转写。放弃这段录音并打开历史记录？",
                    "继续编辑", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (choice != DialogResult.Yes || phase != Phase.Idle || exiting || wavPath != previousWav) return;
            }
            SaveCurrentToHistory();
            ClearAudio();
            BeginHistorySession();
            // Loading an archived pair is not a user edit. Further edits follow the normal draft workflow.
            original.TextChanged -= DraftChanged;
            try { original.Text = entry.Original; }
            finally { original.TextChanged += DraftChanged; }
            result.Text = entry.Prompt;
            savedOriginal = original.Text;
            savedPrompt = result.Text;
            tabs.SelectedTab = activity;
            ExpandResultSource();
            UpdateControls();
            original.Focus();
            original.Select(original.TextLength, 0);
            original.ScrollToCaret();
            Notice("已打开历史记录，可以继续编辑原文。", false);
        }

        private void CopyHistoryText(string text)
        {
            historyCopyStatus.Text = WindowsIO.TryCopy(text) ? "已复制。" : "剪贴板暂时无法使用，请重试。";
        }
    }
}
