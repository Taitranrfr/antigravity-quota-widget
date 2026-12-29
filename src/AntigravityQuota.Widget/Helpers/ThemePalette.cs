using System.Windows.Media;
using AntigravityQuota.Core.Models;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.SolidColorBrush;

namespace AntigravityQuota.Widget.Helpers;

public sealed record ThemePalette(
    MediaBrush SurfaceBg,
    MediaBrush CardBg,
    MediaBrush BorderBrush,
    MediaBrush PrimaryText,
    MediaBrush SecondaryText,
    MediaBrush TrackBg,
    MediaBrush DividerBrush,
    MediaBrush HoverBg,
    MediaBrush BadgeBg,
    MediaBrush AccentBrush,
    MediaBrush NormalBrush,
    MediaBrush WarningBrush,
    MediaBrush CriticalBrush,
    MediaBrush UnknownBrush)
{
    public static ThemePalette Dark { get; } = Create(
        surface: "#EB1E222B",
        card: "#FF272C37",
        border: "#55FFFFFF",
        primaryText: "#FFF5F7FA",
        secondaryText: "#FFA0AABB",
        track: "#33FFFFFF",
        divider: "#30FFFFFF",
        hover: "#26FFFFFF",
        badge: "#2E3B82F6",
        accent: "#FF60A5FA",
        normal: "#FF22C55E",
        warning: "#FFF59E0B",
        critical: "#FFEF4444",
        unknown: "#FF94A3B8");

    public static ThemePalette Light { get; } = Create(
        surface: "#F2F8FAFC",
        card: "#FFFFFFFF",
        border: "#330F172A",
        primaryText: "#FF0F172A",
        secondaryText: "#FF475569",
        track: "#1F0F172A",
        divider: "#240F172A",
        hover: "#140F172A",
        badge: "#1F2563EB",
        accent: "#FF2563EB",
        normal: "#FF16A34A",
        warning: "#FFD97706",
        critical: "#FFDC2626",
        unknown: "#FF64748B");

    public static ThemePalette FromMode(string? mode) =>
        string.Equals(mode, "Light", StringComparison.OrdinalIgnoreCase) ? Light : Dark;

    public MediaBrush GetSeverityBrush(QuotaSeverity severity) => severity switch
    {
        QuotaSeverity.Normal => NormalBrush,
        QuotaSeverity.Warning => WarningBrush,
        QuotaSeverity.Critical => CriticalBrush,
        _ => UnknownBrush
    };

    private static ThemePalette Create(
        string surface,
        string card,
        string border,
        string primaryText,
        string secondaryText,
        string track,
        string divider,
        string hover,
        string badge,
        string accent,
        string normal,
        string warning,
        string critical,
        string unknown)
    {
        return new ThemePalette(
            Brush(surface),
            Brush(card),
            Brush(border),
            Brush(primaryText),
            Brush(secondaryText),
            Brush(track),
            Brush(divider),
            Brush(hover),
            Brush(badge),
            Brush(accent),
            Brush(normal),
            Brush(warning),
            Brush(critical),
            Brush(unknown));
    }

    private static MediaBrush Brush(string hex)
    {
        var color = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var brush = new MediaBrush(color);
        brush.Freeze();
        return brush;
    }
}
