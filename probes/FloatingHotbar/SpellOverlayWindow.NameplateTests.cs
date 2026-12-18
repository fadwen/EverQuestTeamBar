using System.Text.Json;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using B = System.Windows.Media.Imaging;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    internal static void TestCharacterResourceNameplates(Action<bool, string> check)
    {
        foreach (string name in Identity.Classes)
            check(CharacterNameplateResources.ClassHasMana(name) == (name is not ("Warrior" or "Monk" or "Rogue" or "Berserker")),
                name + ": the nameplate shows mana only for a class that uses it.");
        check(!CharacterNameplateResources.ClassHasMana(null) && !CharacterNameplateResources.ClassHasMana("Unknown")
            && CharacterNameplateResources.ClassHasMana("bard"), "Unknown classes do not acquire a mana track, while class matching is case-insensitive.");

        var resources = new CharacterNameplateResources();
        foreach (var mode in Enum.GetValues<AppearanceTheme>())
        {
            resources.SetTheme(FloatingThemes.ForAppTheme(mode));
            foreach (int width in new[] { 120, 240, 360 })
            {
                resources.SetValues(60, 25, 40, "Shaman");
                var pixels = RenderResourcePixels(resources, width, 40);
                M.Color At(int x, int y) => ResourcePixel(pixels, width, x, y);
                check(At(width / 2, 20).A > 0 && At(width * 7 / 10, 20).A == 0
                    && At(width / 2, 20).R > At(width / 2, 20).G,
                    mode + $": at {width}px the pale HP fill occupies the reported fraction of the whole plate.");
                var endurance = At(width / 5, 1); var mana = At(width / 5, 38);
                check(endurance.R > endurance.B && mana.B > mana.R
                    && At(width / 2, 1) != endurance && At(width / 2, 38) != mana,
                    mode + $": at {width}px the thin upper endurance and lower mana tracks keep independent lengths and colors.");
                check(At(0, 0).A == 0 && At(width - 1, 39).A == 0,
                    mode + ": resource paint stays within the nameplate's rounded corners.");
            }
        }

        resources.SetValues(100, 100, 100, "Shaman"); RenderResourcePixels(resources, 200, 40);
        bool measured = resources.IsMeasureValid;
        resources.SetValues(38, 42, 16, "Shaman");
        check(measured && resources.IsMeasureValid && !resources.IsHitTestVisible && !resources.Focusable,
            "Changing resource values does not invalidate measure or add a clickable or focusable surface.");
        resources.SetValues(null, null, null, "Shaman");
        var missing = RenderResourcePixels(resources, 200, 40);
        check(ResourcePixel(missing, 200, 50, 20).A == 0 && resources.Description.Contains("HP unavailable")
            && resources.Description.Contains("Mana unavailable") && resources.Description.Contains("Endurance unavailable"),
            "Missing readings clear all previous fills instead of retaining a last-known or full value.");
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, -1, 101 })
        {
            resources.SetValues(invalid, invalid, invalid, "Shaman");
            var pixels = RenderResourcePixels(resources, 200, 40);
            check(ResourcePixel(pixels, 200, 50, 20).A == 0 && !resources.Description.Contains('%'),
                "Invalid resource percentage " + invalid + " stays unavailable.");
        }
        resources.SetValues(0, 0, 0, "Shaman");
        check(resources.Description == "HP 0% · Endurance 0% · Mana 0%", "Zero remains a real empty reading in the resource description.");
        resources.SetValues(60, 100, 40, "Berserker");
        var melee = RenderResourcePixels(resources, 200, 40);
        check(ResourcePixel(melee, 200, 150, 38).A == 0 && !resources.Description.Contains("Mana"),
            "Switching to Berserker removes the mana track and its stale value.");

        SpellOverlayDefinition ReadColumn(string settings) =>
            JsonSerializer.Deserialize<SpellOverlayDefinition>("{\"id\":\"test\",\"name\":\"Test\",\"character\":\"Alder\",\"spells\":[]" + settings + "}", SpellOverlayStore.Json)!;
        check(ReadColumn("").ShowTargetNameplate, "Older columns default to a visible target nameplate.");
        foreach (var name in new[] { true, false })
        foreach (var health in new[] { true, false })
        {
            string legacy = $",\"showTargetName\":{JsonSerializer.Serialize(name)},\"showTargetHealth\":{JsonSerializer.Serialize(health)}";
            var column = ReadColumn(legacy);
            check(column.ShowTargetNameplate == (name || health), "The combined plate preserves either previously enabled target option.");
            string saved = JsonSerializer.Serialize(column with { ShowTargetNameplate = false }, SpellOverlayStore.Json);
            using var json = JsonDocument.Parse(saved);
            check(!json.RootElement.GetProperty("showTargetNameplate").GetBoolean()
                && !json.RootElement.TryGetProperty("showTargetName", out _) && !json.RootElement.TryGetProperty("showTargetHealth", out _)
                && !JsonSerializer.Deserialize<SpellOverlayDefinition>(saved, SpellOverlayStore.Json)!.ShowTargetNameplate
                && !ReadColumn(",\"showTargetNameplate\":false" + legacy).ShowTargetNameplate,
                "Only the new target option is saved and its explicit value takes precedence over old settings.");
        }

        var fixture = SpellOverlayTests.Fixture();
        var definition = fixture.Definition with { Character = "Alder", PersonaClass = "Shaman" };
        var state = new SpellOverlayState("No target", "", []) { CharacterClass = "Shaman",
            CharacterHealthPercent = 60, CharacterManaPercent = 25, CharacterEndurancePercent = 40 };
        var window = new SpellOverlayWindow(FloatingThemes.ForAppTheme(AppearanceTheme.Dark));
        try
        {
            var minimal = fixture.Definition with { ShowNameplateResources = false, ShowTargetNameplate = false };
            var named = SpellOverlayRules.Evaluate(minimal, fixture.Capture with { TargetHealthPercent = 70 });
            window.Render(minimal, named);
            check(window.targetNameplate.Visibility == W.Visibility.Collapsed && window.nameplateResources.Visibility == W.Visibility.Collapsed
                && window.rows.Count > 0 && window.heading.Text == minimal.Character && window.classBadgeText.Text == "SHM",
                "Hiding both resource displays preserves the badge and spell rows.");
            var empty = SpellOverlayRules.Evaluate(minimal, fixture.Capture with { Target = null });
            window.Render(minimal, empty);
            check(window.targetNameplate.Visibility == W.Visibility.Collapsed && window.hint.Visibility == W.Visibility.Collapsed && window.rows.Count == 0,
                "A hidden target nameplate leaves no empty row or selection prompt.");
            window.Render(minimal, SpellOverlayRules.Evaluate(minimal, null, "Test read failed"));
            check(window.targetNameplate.Visibility == W.Visibility.Visible && window.target.Text == "Reading unavailable"
                && window.targetHealthText.Visibility == W.Visibility.Collapsed, "Reading errors remain visible without a health label.");
            window.Render(minimal, SpellOverlayRules.Evaluate(minimal, null));
            check(window.targetNameplate.Visibility == W.Visibility.Visible && window.target.Text == "Waiting for character",
                "Waiting for a character remains visible even when the target nameplate is hidden.");
            window.Render(fixture.Definition, named);
            check(window.targetNameplate.Visibility == W.Visibility.Visible && window.nameplateResources.Visibility == W.Visibility.Visible
                && window.target.Text == named.Target && window.targetHealthText.Text == "70% HP"
                && window.target.Parent == window.targetHealthText.Parent && window.targetHealthFill.Description == "HP 70%",
                "The target name and percentage share one row over a health-only fill.");
            var longTarget = named with { Target = new string('W', 50), TargetHealthPercent = 100 };
            window.Render(fixture.Definition, longTarget);
            window.targetNameplate.Measure(new(160, double.PositiveInfinity));
            window.targetNameplate.Arrange(new(0, 0, 160, window.targetNameplate.DesiredSize.Height));
            check(window.target.TextTrimming == W.TextTrimming.CharacterEllipsis && window.target.ToolTip.ToString()!.Contains(longTarget.Target)
                && window.targetHealthText.ActualWidth >= window.targetHealthText.DesiredSize.Width - 8 && window.targetHealthText.Text == "100% HP"
                && window.targetHealthFill.ActualWidth == 158, "Narrow plates reserve the percentage and keep the full name on hover.");
            window.Render(fixture.Definition, named with { TargetHealthPercent = 0 });
            check(window.targetHealthText.Text == "0% HP", "Zero target HP is a valid reading.");
            window.Render(fixture.Definition, named with { TargetHealthPercent = 101 });
            check(window.targetHealthText.Text == "HP —" && window.targetHealthFill.Description == "HP unavailable",
                "Unverified HP clears the fill while preserving the target name.");
            window.Render(fixture.Definition, empty);
            check(window.target.Text == "No target" && window.targetHealthText.Visibility == W.Visibility.Collapsed
                && window.targetHealthFill.Description == "HP unavailable", "Clearing the target leaves no stale HP.");
            window.UpdateNameplate(definition, state);
            double? height = null;
            foreach (int width in new[] { 200, 320, 440 })
            {
                window.nameplate.Measure(new(width, double.PositiveInfinity));
                window.nameplate.Arrange(new(0, 0, width, window.nameplate.DesiredSize.Height));
                window.nameplate.UpdateLayout();
                height ??= window.nameplate.ActualHeight;
                check(window.nameplateResources.ActualWidth == width - 2 && window.nameplate.ActualHeight == height,
                    $"Resizing the column to {width}px resizes the full resource plate without changing its height.");
            }
            check(window.heading.Text == "Alder" && window.classBadgeText.Text == "SHM"
                && window.classBadge.ToolTip?.ToString() == "Shaman" && window.heading.ToolTip?.ToString()?.Contains("HP 60%") == true,
                "The character name and class badge stay above the resource fills, with separate class and resource hover details.");
            window.measureNeeded = false;
            window.UpdateNameplate(definition, state with { CharacterHealthPercent = null, CharacterManaPercent = null, CharacterEndurancePercent = null });
            check(!window.measureNeeded && window.nameplateResources.Description.Contains("HP unavailable"),
                "An unavailable refresh clears the integrated nameplate without scheduling column measurement.");
            window.UpdateNameplate(definition, state with { CharacterClass = null });
            check(!window.nameplateResources.Description.Contains("Mana") && window.classBadgeText.Text == "SHM",
                "A saved persona can label a disconnected character without inventing live mana capability.");
            window.currentDefinition = definition with { Spells = [fixture.Definition.Spells[0] with { ClickKey = "Alt+1" }] };
            window.unifiedContainer = true;
            window.UpdateNameplate(definition, state);
            window.UpdateClickHint();
            check(window.heading.ToolTip?.ToString()?.Contains("HP 60%") == true
                && window.heading.ToolTip?.ToString()?.Contains("Mana 25%") == true,
                "Container sender status leaves the character's resource hover details intact.");
        }
        finally { window.Close(); }
    }

    private static byte[] RenderResourcePixels(CharacterNameplateResources element, int width, int height)
    {
        var size = new W.Size(width, height);
        element.Measure(size); element.Arrange(new W.Rect(size)); element.UpdateLayout();
        var bitmap = new B.RenderTargetBitmap(width, height, 96, 96, M.PixelFormats.Pbgra32);
        bitmap.Render(element);
        var pixels = new byte[width * height * 4]; bitmap.CopyPixels(pixels, width * 4, 0); return pixels;
    }

    private static M.Color ResourcePixel(byte[] pixels, int width, int x, int y)
    {
        int index = (y * width + x) * 4;
        return M.Color.FromArgb(pixels[index + 3], pixels[index + 2], pixels[index + 1], pixels[index]);
    }
}
