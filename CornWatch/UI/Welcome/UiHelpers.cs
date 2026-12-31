using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornWatch.UI.Welcome
{
    // The construction helpers CornWatch needs, the same ones as in win11op and CornDownloader.
    // Positions and sizes are in LOGICAL (96-dpi) pixels and are scaled with Dpi.S() inside.
    internal static class uiHelpers
    {
        // Transparent label at (x, y). h = 0 → AutoSize; otherwise a fixed height (the caller's
        // layout sets the width) with an ellipsis on overflow. Mnemonics off so "&" renders.
        public static Label lbl(string text, Font font, Color fg, int x, int y, int h = 0)
        {
            var l = new Label
            {
                Text = text, Font = font, ForeColor = fg, BackColor = Color.Transparent,
                Location = new Point(Dpi.S(x), Dpi.S(y)), AutoSize = h == 0, UseMnemonic = false
            };
            if (h > 0) { l.Height = Dpi.S(h); l.AutoEllipsis = true; }
            return l;
        }

        // 1px border line along a control's bottom edge.
        public static void bottomBorder(Control c) => c.Paint += (s, e) =>
        {
            using var p = new Pen(theme.border);
            e.Graphics.DrawLine(p, 0, c.Height - 1, c.Width, c.Height - 1);
        };
    }
}
