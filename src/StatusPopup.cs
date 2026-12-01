using System.Drawing;
using System.Windows.Forms;

namespace VoicePrompt
{
    // Non-activating status window so recording feedback never takes the insertion focus.
    internal sealed class StatusPopup : Form
    {
        private readonly Label label = new Label();
        private readonly Timer timer = new Timer();
        internal StatusPopup()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = PaperTheme.Line;
            ForeColor = PaperTheme.Ink;
            Padding = new Padding(4, 1, 1, 1);
            label.BackColor = PaperTheme.Paper;
            Font = new Font("Microsoft YaHei UI", 10);
            label.Dock = DockStyle.Fill;
            label.Padding = new Padding(12, 4, 12, 4);
            label.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(label);
            timer.Tick += delegate { timer.Stop(); Hide(); };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var accent = new SolidBrush(PaperTheme.Stamp))
                e.Graphics.FillRectangle(accent, 0, 0, Padding.Left, Height);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20; return p; }
        }
        internal void Display(string text, bool persistent)
        {
            timer.Stop();
            label.Text = text;
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            var width = System.Math.Min(410, screen.Width - 32);
            var height = TextRenderer.MeasureText(text, Font, new Size(width - 32, 300),
                TextFormatFlags.WordBreak).Height + 24;
            SetBounds(screen.Right - width - 16, screen.Bottom - height - 16, width, height);
            if (!Visible) Show();
            if (!persistent) { timer.Interval = 4500; timer.Start(); }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
