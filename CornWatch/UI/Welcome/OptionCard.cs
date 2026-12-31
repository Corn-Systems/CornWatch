using System.ComponentModel;
using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar

namespace CornWatch.UI.Welcome
{
    // One setting: title, description, a switch on the right and an optional status line. The texts
    // are repeated in Dashboard.html (ONLINE_FEATURES), so the start-up dialog and ⚙ Settings match.
    internal class optionCard : cardRow
    {
        private readonly Label _title, _desc, _note;
        private readonly toggleSwitch _switch = new();

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden), Browsable(false)]
        public bool isOn { get => _switch.Checked; set => _switch.Checked = value; }

        private optionCard(string title, string desc, bool on) : base(106)
        {
            _title = uiHelpers.lbl(title, theme.mono(10f, true), theme.textPri, 16, 11, 20);
            _desc  = uiHelpers.lbl(desc, theme.ui(10f), theme.textDim, 16, 34, 40);
            _note  = uiHelpers.lbl("", theme.ui(9f), theme.textDim, 16, 79, 18);
            _switch.Checked        = on;
            _switch.AccessibleName = title;
            _switch.CheckedChanged += (s, e) => Invalidate();
            Controls.AddRange(new Control[] { _title, _desc, _note, _switch });
            layoutRow();
        }

        public static optionCard updates(bool on) => new("Check online for updates",
            "Asks GitHub at launch whether a newer version is out. Nothing is downloaded. " +
            "GitHub sees your IP address and this app's version.", on);

        public static optionCard discord(bool on) => new("Discord Rich Presence",
            "Shows CornWatch, its version, how long it's been open and a link to our website on your Discord profile. " +
            "Never your readings or PC details.", on);

        public void setNote(string text, Color col)
        {
            _note.Text      = text;
            _note.ForeColor = col;
            layoutRow();
        }

        protected override Color stripe => _switch.Checked ? theme.success : theme.border;

        protected override void layoutRow()
        {
            int w = Math.Max(Dpi.S(60), Width - _switch.Width - Dpi.S(48));
            _title.Width = _desc.Width = _note.Width = w;

            // Only as tall as the description and status need: descriptions wrap to different lengths
            _desc.Height  = TextRenderer.MeasureText(_desc.Text, _desc.Font, new Size(w, 0), TextFormatFlags.WordBreak).Height + Dpi.S(2);
            _note.Top     = _desc.Bottom + Dpi.S(4);
            _note.Visible = _note.Text.Length > 0;
            Height        = (_note.Text.Length > 0 ? _note.Bottom : _desc.Bottom) + Dpi.S(11);
            place(Width - Dpi.S(16), _switch);
        }
    }
}
