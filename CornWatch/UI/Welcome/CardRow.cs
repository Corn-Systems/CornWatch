using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornWatch.UI.Welcome
{
    // Bordered list card with a 3px status stripe down its left edge.
    internal abstract class cardRow : Panel
    {
        // height is logical (96-dpi) pixels
        protected cardRow(int height)
        {
            Height      = Dpi.S(height);
            BackColor   = theme.card;
            SizeChanged += (s, e) => layoutRow();   // subscribed after Height, so it can't fire before the subclass builds
        }

        protected abstract Color stripe { get; }
        protected abstract void layoutRow();

        // Right-aligns c against `right` (device pixels), vertically centred (+dy, logical); returns its left edge.
        protected int place(int right, Control c, int dy = 0)
        {
            c.Location = new Point(right - c.Width, (Height - c.Height) / 2 + Dpi.S(dy));
            return c.Left;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(theme.border);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            using var br = new SolidBrush(stripe);
            e.Graphics.FillRectangle(br, 0, 0, Dpi.S(3), Height);
        }
    }
}
