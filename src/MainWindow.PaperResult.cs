using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace VoicePrompt
{
    internal sealed partial class MainWindow
    {
        private readonly CheckBox sourceDisclosure = new CheckBox
        {
            Appearance = Appearance.Button, Checked = true, Text = "原始转写  ▾",
            AccessibleName = "显示原始转写", AutoSize = true, FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleLeft, UseVisualStyleBackColor = false
        };

        private void ExpandResultSource()
        {
            sourceDisclosure.Checked = true;
        }

        private void BuildResultPage()
        {
            var sheet = Grid(activity);
            sheet.Padding = new Padding(44, 14, 26, 14);
            sheet.BackColor = PaperTheme.Paper;
            sheet.Paint += delegate(object sender, PaintEventArgs e)
            {
                int margin = sheet.Padding.Left / 2;
                using (var pen = new Pen(PaperTheme.MarginLine))
                    e.Graphics.DrawLine(pen, margin, 0, margin, sheet.ClientSize.Height);
            };

            var heading = Caption("整理后的提示词");
            heading.AutoSize = true;
            heading.Anchor = AnchorStyles.Left;
            heading.Margin = Padding.Empty;
            heading.Font = PaperTheme.HeadingFont;
            heading.ForeColor = PaperTheme.Ink;
            var header = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header.Controls.Add(heading, 0, 0);
            status.Dock = DockStyle.Fill;
            status.Margin = new Padding(14, 0, 0, 0);
            status.TextAlign = ContentAlignment.MiddleRight;
            status.AutoEllipsis = true;
            status.UseMnemonic = false;
            status.ForeColor = PaperTheme.Accent;
            header.Controls.Add(status, 1, 0);
            FullRow(sheet, header, Math.Max(52, Font.Height * 3));
            FullRow(sheet, new Panel { BackColor = PaperTheme.Line, Margin = Padding.Empty }, 1);

            result.AccessibleName = "整理后的提示词";
            result.BorderStyle = BorderStyle.None;
            result.BackColor = PaperTheme.Paper;
            result.ForeColor = PaperTheme.Ink;
            result.Font = PaperTheme.BodyFont;
            var resultArea = new Panel { Margin = new Padding(0, 17, 0, 6), BackColor = PaperTheme.Paper };
            result.Dock = DockStyle.Fill;
            resultArea.Controls.Add(result);
            var placeholder = new Label { AutoSize = true, Text = "成稿将在这里显示", ForeColor = PaperTheme.Muted,
                BackColor = PaperTheme.Paper, Location = Point.Empty, AccessibleRole = AccessibleRole.StaticText };
            resultArea.Controls.Add(placeholder);
            placeholder.BringToFront();
            result.TextChanged += delegate { placeholder.Visible = result.TextLength == 0; };
            FullRow(sheet, resultArea, -60);

            var resultActions = Buttons();
            resultActions.Margin = Padding.Empty;
            resultActions.FlowDirection = FlowDirection.RightToLeft;
            AddButton(resultActions, copyResult, "复制提示词", delegate { CopyText(result.Text); });
            PaperTheme.StyleButton(copyResult, true);
            AddButton(resultActions, cancel, "取消本次操作", delegate { CancelCurrent(); });
            FullRow(sheet, resultActions, Math.Max(48, copyResult.PreferredSize.Height + 12));

            var sourceHeading = new FlowLayoutPanel { WrapContents = false, Margin = Padding.Empty,
                BackColor = PaperTheme.Paper, Padding = new Padding(0, 4, 0, 0) };
            sourceDisclosure.AccessibleDescription = "展开或收起原文及编辑操作";
            sourceDisclosure.Margin = Padding.Empty;
            sourceDisclosure.ForeColor = PaperTheme.Accent;
            sourceDisclosure.BackColor = PaperTheme.Paper;
            sourceDisclosure.FlatAppearance.BorderSize = 0;
            sourceDisclosure.FlatAppearance.CheckedBackColor = PaperTheme.Paper;
            sourceDisclosure.FlatAppearance.MouseOverBackColor = PaperTheme.Header;
            sourceDisclosure.FlatAppearance.MouseDownBackColor = PaperTheme.Header;
            sourceHeading.Controls.Add(sourceDisclosure);
            sourceHeading.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(PaperTheme.Line) { DashStyle = DashStyle.Dash })
                    e.Graphics.DrawLine(pen, 0, 0, sourceHeading.ClientSize.Width, 0);
            };
            FullRow(sheet, sourceHeading, Math.Max(40, sourceDisclosure.PreferredSize.Height + 10));
            original.AccessibleName = "原始转写（可粘贴或直接编辑）";
            original.ForeColor = PaperTheme.Ink;
            original.BackColor = PaperTheme.Field;
            original.BorderStyle = BorderStyle.None;
            original.MaxLength = 0;
            original.TextChanged += DraftChanged;
            var editor = new Panel { BackColor = PaperTheme.Field, Padding = new Padding(10, 7, 6, 7),
                Margin = new Padding(0, 0, 0, 6) };
            original.Dock = DockStyle.Fill;
            editor.Controls.Add(original);
            FullRow(sheet, editor, -40);

            var actions = Buttons();
            actions.Margin = Padding.Empty;
            AddButton(actions, pasteOriginal, "粘贴文本", delegate { original.Focus(); original.Paste(); });
            AddButton(actions, retryRewrite, "整理文本", async delegate { await RetryRewrite(); });
            AddButton(actions, copyOriginal, "复制原文", delegate { CopyText(original.Text); });
            AddButton(actions, retrySpeech, "重试转写", async delegate { await ProcessRecording(IntPtr.Zero, 0); });
            FullRow(sheet, actions, Math.Max(51, retryRewrite.PreferredSize.Height + 16));

            var editorRow = sheet.RowStyles[sheet.GetRow(editor)];
            var actionRow = sheet.RowStyles[sheet.GetRow(actions)];
            sourceDisclosure.CheckedChanged += delegate
            {
                bool expanded = sourceDisclosure.Checked;
                sheet.SuspendLayout();
                sourceDisclosure.Text = expanded ? "原始转写  ▾" : "原始转写  ▸";
                editor.Visible = actions.Visible = expanded;
                // An AutoSize row with no visible controls takes no space. Keep its saved height for reopening.
                editorRow.SizeType = expanded ? SizeType.Percent : SizeType.AutoSize;
                actionRow.SizeType = expanded ? SizeType.Absolute : SizeType.AutoSize;
                sheet.ResumeLayout(true);
            };
        }
    }
}
