using CornSystems;

namespace CornWatch.UI.Tray;

// Corn Systems colours for the tray menu (ToolStripProfessionalRenderer reads these).
internal sealed class TrayColorTable : ProfessionalColorTable
{
    public TrayColorTable() => UseSystemColors = false;

    public override Color ToolStripDropDownBackground => theme.surface;
    public override Color MenuBorder => theme.border2;
    public override Color MenuItemBorder => theme.border2;
    public override Color MenuItemSelected => theme.surface2;
    public override Color MenuItemSelectedGradientBegin => theme.surface2;
    public override Color MenuItemSelectedGradientEnd => theme.surface2;
    public override Color MenuItemPressedGradientBegin => theme.surface2;
    public override Color MenuItemPressedGradientEnd => theme.surface2;
    public override Color ImageMarginGradientBegin => theme.surface;
    public override Color ImageMarginGradientMiddle => theme.surface;
    public override Color ImageMarginGradientEnd => theme.surface;
    public override Color SeparatorDark => theme.border;
    public override Color SeparatorLight => theme.surface;
    public override Color CheckBackground => theme.accentGlow;
    public override Color CheckSelectedBackground => theme.accentGlow;
    public override Color CheckPressedBackground => theme.accentGlow;
    public override Color ButtonSelectedBorder => theme.accent;
}
