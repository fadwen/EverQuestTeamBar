using D = System.Drawing;
using C = System.Windows.Controls;

namespace TeamBar;

internal static class ButtonIconTests
{
    internal static void Run(string output)
    {
        var checks = new List<string>();
        void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidDataException(message);
            checks.Add(message);
        }
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        EqIconArtworkTests.Run(Check, output);
        BundledEqIconTests.Run(Check, output);
        EqIconCatalogTests.Run(Check, output);
        OverlayButtonEditorTests.Run(Check, output);
        bool localRenderingChecked = SpellOverlayWindow.TestButtonArtwork(Check);
        FloatingReuseTimers(Check, output);
        CollectorFormat.WriteNew(output, new { passed = true, checks, localRenderingChecked, gameInputSent = false });
    }

    private static void FloatingReuseTimers(Action<bool, string> check, string output)
    {
        var look = FloatingThemes.ForApplication(new() { Theme = AppearanceTheme.Dark });
        ButtonMapping[] sample = [
            new("item", "Epic", []) { Icon = EqIconArtwork.Shared.Get("eq:item:584") != null ? "eq:item:584" : "swords" },
            new("aa", "Visage", []) { Icon = "star" }, new("spell", "Roar", [])
        ];
        var times = new Dictionary<string, int?> { ["item"] = 77, ["aa"] = 0, ["spell"] = null };
        var size = FloatingPainter.LogicalSize(sample.Length, FloatingHandle.None);
        using var bitmap = new D.Bitmap(size.Width, size.Height);
        using (var g = D.Graphics.FromImage(bitmap)) FloatingPainter.Draw(g, "", sample, look, reuse: times);
        bitmap.Save(output + ".floating-cooldowns.png", D.Imaging.ImageFormat.Png);
        bool Has(int column, int x, int y, int w, int h, Func<D.Color, bool> match)
        {
            var cell = FloatingPainter.ActionBounds(column, FloatingHandle.None);
            return Enumerable.Range((int)cell.X + x, w).Any(px => Enumerable.Range((int)cell.Y + y, h)
                .Any(py => match(bitmap.GetPixel(px, py))));
        }
        check(Has(0, 42, 7, 45, 13, c => c.R > 130 && c.R > c.G && c.G > c.B)
            && Has(0, 42, 20, 45, 15, c => c.R > 120 && c.B > 120),
            "A floating countdown sits in amber above the label beside the item icon.");
        check(Has(1, 23, 7, 14, 14, c => c.G > 150 && c.G > c.R + 60)
            && Has(2, 9, 7, 60, 13, c => c.G > 120 && c.G > c.R + 30),
            "A ready badge overlaps the top right of the icon and an unknown reading uses the accent above a text-only label.");
    }
}

internal sealed partial class SpellOverlayWindow
{
    internal static bool TestButtonArtwork(Action<bool, string> check)
    {
        const string key = "eq:item:584";
        if (EqIconArtwork.Shared.Get(key) is not { } source) return false;
        var original = SpellDockTests.Buttons()[0];
        var saved = original with { Value = original.Value with { Icon = key } };
        var clients = SpellDockTests.Clients();
        var window = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            window.SetDockButtons([saved], clients);
            window.RenderDockGroups(new("icon-test", "Icon test", "Fixture", [], DockGroups:
                [new("actions", "Actions", SpellDockSide.Top, [saved.Value.Id])]));
            var face = window.dockRows.Single().Border.Child;
            var content = face as C.DockPanel;
            var thumbnail = content?.Children.OfType<C.Image>().SingleOrDefault();
            if (!ReferenceEquals(thumbnail?.Source, source)) throw new InvalidDataException(
                $"Docked {key} resolved to {face?.GetType().Name} with image {thumbnail?.Source?.GetType().Name ?? "missing"}.");
            check(true, "The docked action uses its selected item image.");
            var label = content!.Children.OfType<C.TextBlock>().Single();
            check(label.Text == saved.Value.Label, $"The docked action keeps its name beside the artwork ({label.Text}).");
            var iconOnly = saved with { Value = saved.Value with { Label = "" } };
            window.SetDockButtons([iconOnly], clients);
            var definition = new SpellOverlayDefinition("icon-test", "", "Fixture", [], DockGroups:
                [new("actions", "", SpellDockSide.Top, [iconOnly.Value.Id])]);
            window.Render(definition, new("Test target", "", []));
            var dockButton = window.dockRows.Single().Border;
            var panel = window.dockPanels["actions"].Panel;
            check(dockButton.Child is C.Image { HorizontalAlignment: System.Windows.HorizontalAlignment.Center } icon && ReferenceEquals(icon.Source, source)
                && System.Windows.Automation.AutomationProperties.GetName(dockButton) == iconOnly.Value.ManagementName,
                "A nameless docked button centers the icon and retains an accessible name.");
            check(!SpellOverlayManagerWindow.OverlayTestControls(panel).OfType<C.TextBlock>().Any() &&
                window.heading.Text == definition.CharacterPersona,
                "Nameless groups omit their title row and nameless spell bars show the character without a separator.");
            window.Render(definition with { DockGroups = [definition.DockGroups![0].WithLayout([])] }, new("Test target", "", []));
            check(window.dockPanels.Count == 0 && window.dockRows.Count == 0,
                "Removing the last placement removes the panel and all of its click targets on the next render.");
        }
        finally { window.Close(); }

        var action = StandaloneButtons.Display(saved.Value, clients) with { Label = "" };
        var appearance = new FloatingAppearance();
        var handle = FloatingPainter.HandleFor("", appearance, standalone: true);
        var size = FloatingPainter.LogicalSize(1, handle);
        using var plain = new D.Bitmap(size.Width, size.Height); using var withArt = new D.Bitmap(size.Width, size.Height);
        using (var g = D.Graphics.FromImage(plain)) FloatingPainter.Draw(g, "", [action with { Icon = null }], appearance, standalone: true);
        using (var g = D.Graphics.FromImage(withArt)) FloatingPainter.Draw(g, "", [action], appearance, standalone: true);
        var bounds = FloatingPainter.ActionBounds(0, handle);
        var background = FloatingThemes.Color(appearance.Selected.Bar).ToArgb();
        check(Enumerable.Range(4, (int)bounds.Left - 6).Any(px => Enumerable.Range(size.Height / 2 - 6, 12)
            .Any(py => plain.GetPixel(px, py).ToArgb() != background)), "The left grip is visible beside an untitled standalone.");
        int x = (int)(bounds.Left + (bounds.Width - 24) / 2), y = (int)bounds.Top + ((int)bounds.Height - 24) / 2;
        check(Enumerable.Range(x, 24).Any(px => Enumerable.Range(y, 24).Any(py => plain.GetPixel(px, py) != withArt.GetPixel(px, py))),
            "A nameless standalone centers the artwork inside the clickable button beside its movement handle.");
        return true;
    }
}
