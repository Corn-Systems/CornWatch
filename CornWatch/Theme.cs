namespace CornWatch;

// Corn Systems palette for the WinForms shell. The dashboard itself is themed by the
// CSS variables at the top of Dashboard.html — keep the two in sync.
internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(20, 32, 24);  // #142018  --field
    public static readonly Color Surface = Color.FromArgb(26, 42, 31);  // #1a2a1f  --field-2
    public static readonly Color Surface2 = Color.FromArgb(34, 54, 41);  // #223629  --field-3
    public static readonly Color Border = Color.FromArgb(47, 70, 54);  // #2f4636  --line
    public static readonly Color Border2 = Color.FromArgb(70, 98, 81);  // #466251  --line-2

    public static readonly Color Accent = Color.FromArgb(246, 196, 69);  // #f6c445  --kernel
    public static readonly Color AccentGlow = Color.FromArgb(54, 57, 31);  // #36391f  gold tint
    public static readonly Color Sky = Color.FromArgb(185, 168, 255);  // #b9a8ff  --sky

    public static readonly Color Dusk = Color.FromArgb(27, 21, 69);  // #1b1545  --dusk-deep  title bar, header
    public static readonly Color DuskLine = Color.FromArgb(58, 48, 128);  // #3a3080  --dusk-line

    public static readonly Color Success = Color.FromArgb(34, 197, 94);  // #22c55e  green
    public static readonly Color Warning = Color.FromArgb(240, 163, 94);  // #f0a35e  orange, kept apart from the gold accent
    public static readonly Color Danger = Color.FromArgb(248, 113, 113);  // #f87171  red

    public static readonly Color TextPri = Color.FromArgb(238, 240, 220);  // #eef0dc  --husk
    public static readonly Color TextDim = Color.FromArgb(184, 195, 173);  // #b8c3ad  --husk-dim
    public static readonly Color TextSec = Color.FromArgb(142, 156, 135);  // #8e9c87  --husk-mute

    // Same rule as levelColor() in Dashboard.html and as HealthEvaluator: red above the critical
    // threshold, amber above the warning one, so a colour always agrees with the alert list.
    public static Color ForLevel(float value, float warn, float crit) =>
        value > crit ? Danger : value > warn ? Warning : Success;
}
