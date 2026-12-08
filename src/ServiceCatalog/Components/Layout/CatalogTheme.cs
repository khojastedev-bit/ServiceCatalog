using MudBlazor;

namespace ServiceCatalog.Components.Layout;

/// <summary>MudBlazor theme matching the original catalog: Segoe UI, navy primary, square-ish controls.</summary>
public static class CatalogTheme
{
    private static readonly string[] Font = ["Segoe UI", "Tahoma", "sans-serif"];

    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1f4b73",
            Secondary = "#526070",
            TextPrimary = "#1c2430",
            TextSecondary = "#526070",
            Background = "#f4f6f8",
            Surface = "#ffffff",
            LinesDefault = "#d8dee6",
            LinesInputs = "#c5ced8",
            AppbarBackground = "#ffffff",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = Font, FontSize = "14px" },
            Button = new ButtonTypography { FontFamily = Font, FontSize = "14px", TextTransform = "none", FontWeight = "400" },
            Body1 = new Body1Typography { FontFamily = Font, FontSize = "14px" },
            Body2 = new Body2Typography { FontFamily = Font, FontSize = "13px" },
            Caption = new CaptionTypography { FontFamily = Font, FontSize = "12px" },
            H6 = new H6Typography { FontFamily = Font, FontSize = "15px", FontWeight = "700" },
        },
        LayoutProperties = new LayoutProperties { DefaultBorderRadius = "6px" },
    };
}
