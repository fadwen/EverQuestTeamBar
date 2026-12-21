using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private string[] ColumnCharacterNames() => detected.Select(c => c.Character.Name)
        .Concat(definitions.Select(b => b.Character)).Where(n => !string.IsNullOrWhiteSpace(n))
        .Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();

    private void LoadPersonaOptions()
    {
        UpdateColumnHeading();
        ColumnPersonas.Children.Clear();
        if (selected is not null) RenderPersonas(ColumnPersonas, selected, SetColumnPersonas);
    }

    private void UpdateColumnHeading()
    {
        ColumnHeading.Text = selected?.Character is { Length: > 0 } name ? name : "Character column";
        ColumnStatus.Content = selected is null ? null : ColumnAvailabilityNote(selected);
    }

    private static SpellOverlayDefinition WithPersonas(SpellOverlayDefinition bar, string[] classes)
    {
        string? primary = classes.Length == 0 ? bar.PersonaClass :
            classes.Contains(bar.PersonaClass, StringComparer.OrdinalIgnoreCase) ? bar.PersonaClass : classes[0];
        return bar with { PersonaClass = primary, VisibleClasses = classes.Length == 1 ? null : classes };
    }

    private void SetColumnPersonas(string[] classes)
    {
        if (selected is null) return;
        var next = WithPersonas(selected, classes);
        if (selected.Name == selected.PersonaClass + " Bar")
        {
            next = next with { Name = next.PersonaClass + " Bar" };
            loading = true;
            try { OverlayName.Text = next.Name; }
            finally { loading = false; }
        }
        Replace(next);
        UpdateColumnHeading();
        ResetPickerForBar();
        RefreshActionRows();
        _ = RefreshEditorCatalog();
    }

    // Use the same selection rules in the new-column preview and the saved-column inspector.
    private void RenderPersonas(C.StackPanel host, SpellOverlayDefinition bar, Action<string[]> apply)
    {
        host.Children.Clear();
        var chosen = new HashSet<string>(bar.VisibleClasses ?? (bar.PersonaClass is { } persona ? [persona] : []),
            StringComparer.OrdinalIgnoreCase);
        var known = definitions.Where(b => string.Equals(b.Character, bar.Character, StringComparison.OrdinalIgnoreCase))
            .SelectMany(b => b.VisibleClasses ?? (b.PersonaClass is { } name ? [name] : Array.Empty<string>()))
            .Concat(detected.Where(c => c.Character.Name.Equals(bar.Character, StringComparison.OrdinalIgnoreCase)).Select(c => c.Character.Class))
            .Concat(chosen).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (bar.VisibleClasses is not [] && bar.PersonaClass is { } primary) known.Add(primary);
        var top = new C.Primitives.UniformGrid { Columns = 2 };
        var more = new C.Primitives.UniformGrid { Columns = 2 };
        var boxes = new List<C.CheckBox>();
        C.CheckBox Option(string caption) => new() { Content = caption, Margin = new(0, 4, 4, 4) };
        var any = Option("Any class");
        top.Children.Add(any);
        void Sync()
        {
            any.IsChecked = chosen.Count == 0;
            foreach (var box in boxes) box.IsChecked = chosen.Contains((string)box.Content);
        }
        any.Click += (_, _) =>
        {
            if (chosen.Count == 0) { Sync(); return; }
            chosen.Clear(); Sync(); apply([]);
        };
        foreach (string name in Identity.Classes)
        {
            var box = Option(name);
            box.Click += (_, _) =>
            {
                if (box.IsChecked == true) chosen.Add(name);
                else if (chosen.Count > 1) chosen.Remove(name);
                else { Sync(); return; }
                Sync();
                apply(Identity.Classes.Where(chosen.Contains).ToArray());
            };
            boxes.Add(box);
            (known.Contains(name) ? top : more).Children.Add(box);
        }
        Sync();
        host.Children.Add(top);
        if (more.Children.Count > 0)
            host.Children.Add(new C.Expander { Header = "Other classes", Content = more, Foreground = Foreground,
                HorizontalContentAlignment = W.HorizontalAlignment.Stretch, Margin = new(0,4,0,0) });
    }

    private void InheritNameplates_Click(object sender, W.RoutedEventArgs e)
    {
        if (loading || selected is null || SelectedContainer is not { } dock) return;
        bool inherit = UseDockNameplates.IsChecked == true;
        Replace(selected with
        {
            UseDockNameplates = inherit,
            ShowNameplateResources = inherit ? dock.ShowNameplateResources : columnResourcesInput.IsChecked == true,
            ShowTargetNameplate = inherit ? dock.ShowTargetNameplate : columnTargetNameplateInput.IsChecked == true
        });
        loading = true;
        try { LoadColumnSettings(); }
        finally { loading = false; }
        RefreshActionRows();
    }
}
