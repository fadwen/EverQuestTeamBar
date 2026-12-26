using C = System.Windows.Controls;
using M = System.Windows.Media;
using W = System.Windows;
using System.Windows.Media.Effects;

namespace TeamBar;

internal static class ShortcutEditHighlight
{
    // Same steady rim, bright gold, and amber halo as a favorited DKP item.
    internal static readonly M.Color Rim = M.Color.FromRgb(0xFF, 0xE5, 0x8F);
    internal static readonly M.Color Gold = M.Color.FromRgb(0xF3, 0xCC, 0x49);
    internal static readonly M.Color Amber = M.Color.FromRgb(0xDA, 0xA4, 0x1B);
    internal static readonly M.SolidColorBrush GoldBrush = FrozenBrush(Gold);
    private static readonly M.SolidColorBrush rimBrush = FrozenBrush(Rim);
    private static readonly DropShadowEffect glow = CreateGlow(Amber);
    internal static readonly M.Color Platinum = M.Color.FromRgb(0xEF, 0xF6, 0xFF);
    internal static readonly M.Color Silver = M.Color.FromRgb(0xAB, 0xC4, 0xE2);
    private static readonly M.SolidColorBrush platinumBrush = FrozenBrush(Platinum);
    private static readonly M.SolidColorBrush silverBrush = FrozenBrush(Silver);
    private static readonly DropShadowEffect silverGlow = CreateGlow(Silver);

    internal static void Apply(C.Border outline, W.UIElement? badge = null, bool platinum = false)
    {
        outline.BorderBrush = platinum ? platinumBrush : rimBrush;
        outline.BorderThickness = new(2);
        outline.Effect = platinum ? silverGlow : glow;
        outline.IsHitTestVisible = false;
        var inside = new C.Grid();
        var ring = new C.Border
        {
            BorderBrush = platinum ? silverBrush : GoldBrush, BorderThickness = new(1), CornerRadius = new(Math.Max(0, outline.CornerRadius.TopLeft - 2))
        };
        inside.Children.Add(ring);
        if (badge is not null) inside.Children.Add(badge);
        outline.Child = inside;
    }

    private static M.SolidColorBrush FrozenBrush(M.Color color)
    {
        var brush = new M.SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static DropShadowEffect CreateGlow(M.Color color)
    {
        var shadow = new DropShadowEffect { Color = color, BlurRadius = 9, ShadowDepth = 0, Opacity = 0.95 };
        shadow.Freeze();
        return shadow;
    }
}
