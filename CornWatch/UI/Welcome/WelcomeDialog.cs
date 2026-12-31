using CornSystems;   // shared theme, Dpi, DarkTitleBar and CornScrollBar
using CornWatch.Core;

namespace CornWatch.UI.Welcome
{
    // Shown at the first launch (and again when the privacy policy changes): the policy, and one
    // question each for the update check and Discord. Both start off. The policy has to be accepted
    // to use the app: closing the window any other way saves nothing, and Program then exits.
    // It runs before the main window exists, so nothing is monitored or contacted until then.
    internal class welcomeDialog : Form
    {
        private static welcomeDialog? _open;

        private optionCard _updates, _discord;
        private bool _placed;

        private welcomeDialog(AppSettings settings)
        {
            Dpi.Update(this);
            _updates        = optionCard.updates(settings.CheckForUpdates);
            _discord        = optionCard.discord(settings.DiscordRichPresence);
            AutoScaleMode   = AutoScaleMode.None;
            Text            = AppInfo.Name;
            BackColor       = theme.bg;
            ForeColor       = theme.textPri;
            StartPosition   = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = MinimizeBox = false;   // stays in the taskbar: there is no main window to find it by
            DarkTitleBar.Apply(this, theme.dusk, theme.textPri, theme.duskLine);
            build();
            DpiLayout.Attach(this, rescale);
        }

        // On a monitor with a different scale, everything is built again at that scale
        private bool rescale()
        {
            var old = Controls.Cast<Control>().ToArray();
            bool updates = _updates.isOn, discord = _discord.isOn;
            Controls.Clear();
            _updates = optionCard.updates(updates);
            _discord = optionCard.discord(discord);
            build();
            foreach (var c in old) c.Dispose();
            if (!_placed) CenterToScreen();
            return true;
        }

        private void build()
        {
            // Shorter on small screens (the policy scrolls), so Accept is always reachable
            var area   = (IsHandleCreated ? Screen.FromHandle(Handle) : Screen.FromPoint(Cursor.Position)).WorkingArea;
            int height = Math.Min(Dpi.S(620), area.Height - Dpi.S(40));
            Font       = theme.ui(10f);
            ClientSize = new Size(Dpi.S(680), height);

            int x = Dpi.S(20), w = ClientSize.Width - Dpi.S(40);
            // The line break is fixed so wrapping can never separate the gear from "Settings"
            var intro = uiHelpers.lbl("Two optional features. Both are off unless you turn them on.\nYou can change them any time in ⚙ Settings, top right.",
                                      theme.ui(10f), theme.textDim, 20, 44, 40);
            intro.Width = w;
            _updates.SetBounds(x, Dpi.S(92),  w, _updates.Height);
            _discord.setNote(discordPresence.clientId.Length == 0 ? "Not available in this version yet. Your choice is saved for when it is." : "", theme.warning);
            _discord.SetBounds(x, _updates.Bottom + Dpi.S(8), w, _discord.Height);

            var policyLbl = uiHelpers.lbl("// PRIVACY POLICY", theme.mono(9f, true), theme.accent, 20, 0);
            policyLbl.Top = _discord.Bottom + Dpi.S(16);
            int policyTop = policyLbl.Top + Dpi.S(24);

            var policyHost = new Panel { BackColor = theme.card, Padding = new Padding(Dpi.S(12)), Bounds = new Rectangle(x, policyTop, w, height - Dpi.S(62) - policyTop) };
            policyHost.Controls.Add(new policyBox());

            var go = new flatButton("Accept", theme.accent) { Size = new Size(Dpi.S(140), Dpi.S(36)), Font = theme.mono(10f, true), DialogResult = DialogResult.OK };
            go.Location  = new Point(ClientSize.Width - go.Width - Dpi.S(20), height - Dpi.S(50));
            AcceptButton = go;

            Controls.AddRange(new Control[]
            {
                uiHelpers.lbl("// BEFORE YOU START", theme.mono(11f, true), theme.accent, 20, 16), intro, _updates, _discord,
                policyLbl, policyHost, go,
            });
            ActiveControl = go;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _placed = true;
            Activate();
        }

        // True when the current policy is accepted, now or earlier. False when the user closed the window instead.
        public static bool ensureAccepted(AppSettings settings)
        {
            if (!settings.NeedsWelcome) return true;
            using var dlg = _open = new welcomeDialog(settings);
            try
            {
                if (dlg.ShowDialog() != DialogResult.OK)
                {
                    SessionLog.Write("[PRIVACY] policy not accepted, closing");
                    return false;
                }
            }
            finally { _open = null; }
            settings.CheckForUpdates      = dlg._updates.isOn;
            settings.DiscordRichPresence  = dlg._discord.isOn;
            settings.PrivacyPolicyVersion = privacyPolicy.version;
            SettingsManager.Save();
            SessionLog.Write($"[PRIVACY] policy v{privacyPolicy.version} accepted (updates={dlg._updates.isOn}, discord={dlg._discord.isOn})");
            return true;
        }

        // CornWatch was launched again while the question is still open (called on a thread-pool thread)
        public static void bringToFront()
        {
            var dlg = _open;
            try { dlg?.BeginInvoke(() => { dlg.WindowState = FormWindowState.Normal; dlg.Activate(); }); }
            catch (InvalidOperationException) { /* just closed, or not shown yet */ }
        }
    }
}
