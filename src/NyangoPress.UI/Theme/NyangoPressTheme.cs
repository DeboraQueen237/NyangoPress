using MudBlazor;

namespace NyangoPress.UI.Theme;

/// <summary>
/// Thème Royal Atelier Press — Indigo Profond (#14213D), Émeraude Satinée (#0D9488 / #2DD4BF)
/// et Or Champagne (#D99B26 / #F5C156), conçu pour un confort visuel optimal sur écran Desktop.
/// </summary>
public static class NyangoPressTheme
{
    public const string RoyalIndigo = "#14213D";
    public const string DeepNavy = "#0E1A30";
    public const string SatinTeal = "#0D9488";
    public const string LuminousAqua = "#2DD4BF";
    public const string ChampagneGold = "#D99B26";
    public const string WarmGold = "#F5C156";
    public const string Slate = "#64748B";

    private static readonly string[] TitleFont = ["Poppins", "Segoe UI Variable Display", "Segoe UI", "Inter", "sans-serif"];
    private static readonly string[] BodyFont = ["Inter", "Segoe UI Variable Text", "Segoe UI", "Roboto", "sans-serif"];

    public static readonly MudTheme Theme = Create();

    public static MudTheme Create() => new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = RoyalIndigo,
            Secondary = SatinTeal,
            Tertiary = ChampagneGold,
            Info = "#0284C7",
            Success = "#15803D",
            Warning = "#D97706",
            Error = "#DC2626",
            Background = "#F5F6FA",
            Surface = "#FFFFFF",
            DrawerBackground = DeepNavy,
            DrawerText = "#E2E8F0",
            DrawerIcon = LuminousAqua,
            AppbarBackground = "#FFFFFF",
            AppbarText = RoyalIndigo,
            TextPrimary = "#0F172A",
            TextSecondary = "#475569",
            ActionDefault = Slate,
            LinesDefault = "#E2E8F0",
            TableLines = "#E5E7EB",
            Divider = "#E2E8F0",
            OverlayDark = "rgba(10, 19, 38, 0.56)"
        },
        PaletteDark = new PaletteDark
        {
            Primary = LuminousAqua,
            Secondary = SatinTeal,
            Tertiary = WarmGold,
            Info = "#38BDF8",
            Success = "#22C55E",
            Warning = "#FBBF24",
            Error = "#F87171",
            Background = "#090F1D",
            Surface = "#111C31",
            DrawerBackground = "#0B1325",
            DrawerText = "#E2E8F0",
            DrawerIcon = LuminousAqua,
            AppbarBackground = "#0E182D",
            AppbarText = "#F8FAFC",
            TextPrimary = "#F1F5F9",
            TextSecondary = "#94A3B8",
            ActionDefault = "#CBD5E1",
            LinesDefault = "#1E2F4D",
            TableLines = "#1E2F4D",
            Divider = "#1E2F4D",
            OverlayDark = "rgba(5, 10, 20, 0.78)"
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "14px",
            DrawerWidthLeft = "268px",
            AppbarHeight = "64px"
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = BodyFont, FontSize = "0.9375rem", LineHeight = "1.5" },
            H1 = new H1Typography { FontFamily = TitleFont, FontSize = "2.25rem", FontWeight = "700", LineHeight = "1.2" },
            H2 = new H2Typography { FontFamily = TitleFont, FontSize = "1.875rem", FontWeight = "700", LineHeight = "1.25" },
            H3 = new H3Typography { FontFamily = TitleFont, FontSize = "1.5rem", FontWeight = "600", LineHeight = "1.3" },
            H4 = new H4Typography { FontFamily = TitleFont, FontSize = "1.25rem", FontWeight = "700", LineHeight = "1.35" },
            H5 = new H5Typography { FontFamily = TitleFont, FontSize = "1.125rem", FontWeight = "700", LineHeight = "1.4" },
            H6 = new H6Typography { FontFamily = TitleFont, FontSize = "1rem", FontWeight = "600", LineHeight = "1.4" },
            Subtitle1 = new Subtitle1Typography { FontFamily = BodyFont, FontWeight = "500" },
            Subtitle2 = new Subtitle2Typography { FontFamily = BodyFont, FontWeight = "600" },
            Body1 = new Body1Typography { FontFamily = BodyFont },
            Body2 = new Body2Typography { FontFamily = BodyFont },
            Button = new ButtonTypography { FontFamily = BodyFont, FontWeight = "600", TextTransform = "none" },
            Caption = new CaptionTypography { FontFamily = BodyFont },
            Overline = new OverlineTypography { FontFamily = BodyFont }
        }
    };
}
