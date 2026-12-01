using System;
using System.Drawing;
using System.Windows.Forms;

namespace VoicePrompt
{
    internal static class PaperTheme
    {
        private static Color Theme(int rgb, Color accessible)
        {
            return SystemInformation.HighContrast ? accessible : Color.FromArgb(255, Color.FromArgb(rgb));
        }

        internal static readonly Color Paper = Theme(0xfaf4e8, SystemColors.Window);
        internal static readonly Color Header = Theme(0xf4eddf, SystemColors.Control);
        internal static readonly Color Field = Theme(0xfffaf1, SystemColors.Window);
        internal static readonly Color Ink = Theme(0x392c29, SystemColors.WindowText);
        internal static readonly Color Muted = Theme(0x736358, SystemColors.WindowText);
        internal static readonly Color Line = Theme(0xcfc0aa, SystemColors.WindowFrame);
        internal static readonly Color MarginLine = Theme(0xd9b6a6, SystemColors.WindowFrame);
        internal static readonly Color Accent = Theme(0x833a2a, SystemColors.WindowText);
        internal static readonly Color Stamp = Theme(0x713c2e, SystemColors.Highlight);
        internal static readonly Color OnStamp = Theme(0xfff9f1, SystemColors.HighlightText);
        internal static readonly Font UiFont = new Font("Microsoft YaHei UI", 9.5f);
        internal static readonly Font BodyFont = new Font("SimSun", 15f);
        internal static readonly Font HeadingFont = new Font("SimSun", 16f, FontStyle.Bold);

        internal static void StyleButton(Button button, bool primary = false)
        {
            button.FlatStyle = SystemInformation.HighContrast ? FlatStyle.System : FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.BackColor = primary ? Stamp : Field;
            button.ForeColor = primary ? OnStamp : Ink;
            button.FlatAppearance.BorderColor = primary ? Stamp : Line;
            button.FlatAppearance.MouseOverBackColor = primary ? Accent : Header;
            button.FlatAppearance.MouseDownBackColor = primary ? Stamp : Header;
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.Padding = new Padding(10, 2, 10, 2);
        }
    }

    // Native tab selection, accessibility and keyboard navigation with a paper-colored tab strip.
    internal sealed class PaperTabs : TabControl
    {
        internal PaperTabs()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SizeMode = TabSizeMode.Fixed;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            using (Graphics surface = CreateGraphics())
            {
                float scale = surface.DpiX / 96f;
                ItemSize = new Size((int)Math.Round(100 * scale), (int)Math.Round(38 * scale));
            }
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(PaperTheme.Paper);
            if (TabCount == 0) return;
            int baseline = GetTabRect(0).Bottom;
            using (var background = new SolidBrush(PaperTheme.Header))
                g.FillRectangle(background, 0, 0, ClientSize.Width, baseline);
            using (var border = new Pen(PaperTheme.Line))
                g.DrawLine(border, 0, baseline, ClientSize.Width, baseline);
            for (int i = 0; i < TabCount; i++)
            {
                Rectangle box = GetTabRect(i);
                bool selected = i == SelectedIndex;
                Color text = selected ? PaperTheme.Accent : PaperTheme.Muted;
                TextRenderer.DrawText(g, TabPages[i].Text, Font, box, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                if (selected)
                {
                    int inset = box.Width / 5;
                    using (var brush = new SolidBrush(PaperTheme.Stamp))
                        g.FillRectangle(brush, box.Left + inset, baseline - 2, box.Width - inset * 2, 3);
                    if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(box, -3, -4));
                }
            }
        }
    }
}
