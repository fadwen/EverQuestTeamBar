using W = System.Windows;
using M = System.Windows.Media;
namespace TeamBar;

// One drawing behind the name and class badge. Changing a resource does not
// invalidate measure, resize the column, animate, or add an input surface.
internal sealed class CharacterNameplateResources : W.FrameworkElement
{
    private const double TrackHeight = 2;
    private double? health, mana, endurance;
    private bool hasMana;
    private M.Brush healthBrush = M.Brushes.Transparent, enduranceBrush = M.Brushes.Transparent,
        manaBrush = M.Brushes.Transparent, trackBrush = M.Brushes.Transparent;
    private W.Size clipSize;
    private M.RectangleGeometry? roundedClip;

    private readonly bool healthOnly;

    internal CharacterNameplateResources(bool healthOnly = false)
    {
        this.healthOnly = healthOnly;
        IsHitTestVisible = false; Focusable = false;
        UseLayoutRounding = true; SnapsToDevicePixels = true;
    }

    internal static bool ClassHasMana(string? characterClass) => SpellColumnLayout.ClassBadge(characterClass) is
        "CLR" or "PAL" or "RNG" or "SHD" or "DRU" or "BRD" or "SHM" or "NEC" or "WIZ" or "MAG" or "ENC" or "BST";

    internal void SetValues(double? hp, double? mp, double? ep, string? characterClass)
    {
        static double? Valid(double? value) => value is { } number && double.IsFinite(number) && number >= 0 && number <= 100 ? number : null;
        bool nextHasMana = !healthOnly && ClassHasMana(characterClass);
        var nextHealth = Valid(hp); var nextMana = nextHasMana ? Valid(mp) : null; var nextEndurance = Valid(ep);
        if (health == nextHealth && mana == nextMana && endurance == nextEndurance && hasMana == nextHasMana) return;
        health = nextHealth; mana = nextMana; endurance = nextEndurance; hasMana = nextHasMana;
        InvalidateVisual();
    }

    internal string Description
    {
        get
        {
            static string Value(string label, double? percent) => label + (percent is { } p ? $" {p:0.#}%" : " unavailable");
            if (healthOnly) return Value("HP", health);
            return Value("HP", health) + " · " + Value("Endurance", endurance) + (hasMana ? " · " + Value("Mana", mana) : "");
        }
    }

    internal void SetTheme(FloatingTheme theme)
    {
        bool light = FloatingThemes.Color(theme.Button).GetBrightness() > .5f;
        healthBrush = FrozenBrush(light ? "#36BD6971" : "#52D9959D");
        enduranceBrush = FrozenBrush(light ? "#A38224" : "#DCC373");
        manaBrush = FrozenBrush(light ? "#3F79AB" : "#79B5DF");
        var line = (M.Color)M.ColorConverter.ConvertFromString(theme.ButtonBorder);
        var neutral = new M.SolidColorBrush(M.Color.FromArgb(92, line.R, line.G, line.B)); neutral.Freeze(); trackBrush = neutral;
        InvalidateVisual();
    }

    private static M.Brush FrozenBrush(string color)
    {
        var brush = new M.SolidColorBrush((M.Color)M.ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush;
    }

    protected override void OnRender(M.DrawingContext drawing)
    {
        base.OnRender(drawing);
        var size = RenderSize;
        if (size.Width <= 0 || size.Height <= 0) return;
        if (roundedClip is null || clipSize != size)
        {
            clipSize = size;
            roundedClip = new(new W.Rect(size), 5, 5); roundedClip.Freeze();
        }
        drawing.PushClip(roundedClip);
        if (health is > 0) drawing.DrawRectangle(healthBrush, null, new(0, 0, size.Width * health.Value / 100, size.Height));
        if (!healthOnly) DrawTrack(drawing, size.Width, 0, endurance, enduranceBrush);
        if (hasMana) DrawTrack(drawing, size.Width, Math.Max(0, size.Height - TrackHeight), mana, manaBrush);
        drawing.Pop();
    }

    private void DrawTrack(M.DrawingContext drawing, double width, double top, double? percent, M.Brush fill)
    {
        drawing.DrawRectangle(trackBrush, null, new(0, top, width, TrackHeight));
        if (percent is > 0) drawing.DrawRectangle(fill, null, new(0, top, width * percent.Value / 100, TrackHeight));
    }
}
