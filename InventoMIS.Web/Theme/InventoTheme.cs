using MudBlazor;

namespace InventoMIS.Web.Theme;

/// <summary>Centralized MudBlazor theme — the single place branding is defined.</summary>
public static class InventoTheme
{
    public static readonly MudTheme Default = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#156064",
            Secondary = "#f9a03f",
            AppbarBackground = "#156064",
            Background = "#f5f7f7",
            DrawerBackground = "#ffffff",
        },
    };
}
