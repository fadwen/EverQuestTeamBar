using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

// Both XAML and the pencil popover supply just the sections supported by the
// action. Keep keyboard traversal and the visual order identical in each host.
public class ActionEditor : C.StackPanel
{
    internal static readonly TimeSpan AutoSaveDelay = TimeSpan.FromMilliseconds(500);
    protected enum Section { Identity, Behavior, Repeat, Guard, Cooldown, Tracking, Display, Advanced }
    private readonly Dictionary<Section, W.UIElement?> slots = new();
    public W.UIElement? Identity { get => slots.GetValueOrDefault(Section.Identity); set => Set(Section.Identity, value); }
    public W.UIElement? Behavior { get => slots.GetValueOrDefault(Section.Behavior); set => Set(Section.Behavior, value); }
    public W.UIElement? Repeat { get => slots.GetValueOrDefault(Section.Repeat); set => Set(Section.Repeat, value); }
    public W.UIElement? Guard { get => slots.GetValueOrDefault(Section.Guard); set => Set(Section.Guard, value); }
    public W.UIElement? Cooldown { get => slots.GetValueOrDefault(Section.Cooldown); set => Set(Section.Cooldown, value); }
    public W.UIElement? Tracking { get => slots.GetValueOrDefault(Section.Tracking); set => Set(Section.Tracking, value); }
    public W.UIElement? Display { get => slots.GetValueOrDefault(Section.Display); set => Set(Section.Display, value); }
    public W.UIElement? Advanced { get => slots.GetValueOrDefault(Section.Advanced); set => Set(Section.Advanced, value); }

    private readonly Dictionary<Section, C.StackPanel> groups = new();

    protected void AddCard(params Section[] sections)
    {
        var content = new C.StackPanel();
        var card = new C.Border { Child = content, Visibility = W.Visibility.Collapsed };
        card.SetResourceReference(StyleProperty, "ActionCard");
        Children.Add(card);
        foreach (var section in sections) groups.Add(section, content);
    }

    private void Set(Section section, W.UIElement? value)
    {
        var panel = groups.GetValueOrDefault(section, this);
        var old = slots.GetValueOrDefault(section);
        if (old == value) return;
        if (old != null) panel.Children.Remove(old);
        slots[section] = value;
        if (value != null)
            panel.Children.Insert(slots.Count(pair => pair.Key < section && pair.Value != null &&
                groups.GetValueOrDefault(pair.Key, this) == panel), value);
        // Each card follows its first control, including when switching to a
        // preset that hides the entire target or shortcut section.
        if (panel != this && panel.Parent is C.Border card)
        {
            if (panel.Children.Count == 0) card.Visibility = W.Visibility.Collapsed;
            else card.SetBinding(VisibilityProperty, new W.Data.Binding(nameof(Visibility)) { Source = panel.Children[0] });
        }
    }

    internal static C.TextBlock CardHeading(string text)
    {
        var heading = new C.TextBlock { Text = text };
        heading.SetResourceReference(StyleProperty, "ActionHeading");
        return heading;
    }

    internal static C.TextBlock Heading(string text)
    {
        var heading = new C.TextBlock { Text = text, FontWeight = W.FontWeights.SemiBold, Margin = new(0,0,0,6) };
        heading.SetResourceReference(C.TextBlock.ForegroundProperty, "Accent");
        return heading;
    }
}

public class ButtonSettingsEditor : ActionEditor
{
    public ButtonSettingsEditor()
    {
        AddCard(Section.Identity, Section.Display);
        AddCard(Section.Behavior, Section.Repeat);
        AddCard(Section.Guard, Section.Cooldown, Section.Tracking);
        AddCard(Section.Advanced);
    }
}

public sealed class TrackedEffectFields : C.StackPanel
{
    private readonly C.Expander section = new() { Header = "Tracked target effect", Margin = new(0,12,0,0) };
    private readonly C.TextBlock hint = new() { Margin = new(0,4,0,6), TextWrapping = W.TextWrapping.Wrap };
    private readonly C.TextBox query = new() { MaxLength = 100 };
    private readonly C.StackPanel results = new();
    private readonly C.Button clear = new() { Content = "Clear effect", HorizontalAlignment = W.HorizontalAlignment.Left, Margin = new(0,5,0,0) };
    private Func<IReadOnlyDictionary<int,string>>? catalog;
    private IReadOnlyDictionary<int,string>? names;
    private Action<SpellAlternative?>? save;
    internal SpellAlternative? Selection { get; private set; }

    public TrackedEffectFields()
    {
        var panel = new C.StackPanel { Margin = new(3,6,3,0) };
        section.Content = panel;
        section.SetResourceReference(C.Control.ForegroundProperty, "Text");
        Children.Add(section);
        W.Automation.AutomationProperties.SetName(query, "Find target effect");
        panel.Children.Add(new C.TextBlock { Text = "Track the column character’s effect on their target.", TextWrapping = W.TextWrapping.Wrap });
        hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        panel.Children.Add(hint);
        panel.Children.Add(query);
        panel.Children.Add(new C.ScrollViewer { Content = results, MaxHeight = 130, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto });
        panel.Children.Add(clear);
        query.TextChanged += (_, _) => Search();
        clear.Click += (_, _) => Choose(null);
    }

    internal void Load(SpellAlternative? effect, Func<IReadOnlyDictionary<int,string>> provider, Action<SpellAlternative?> changed)
    {
        catalog = provider;
        names = null;
        save = changed;
        section.IsExpanded = effect != null;
        Show(effect);
    }

    private void Show(SpellAlternative? effect)
    {
        Selection = effect;
        clear.Visibility = effect is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        query.Clear();
        hint.Text = effect?.Name ?? "Search by name with at least three letters.";
    }

    private void Choose(SpellAlternative? effect)
    {
        Show(effect);
        save?.Invoke(effect);
    }

    private void Search()
    {
        results.Children.Clear();
        var term = query.Text.Trim();
        if (term.Length < 3 || catalog is null) return;
        try { names ??= catalog(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        { hint.Text = error.Message; return; }
        foreach (var pair in names.Where(p => p.Value.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Value.Equals(term, StringComparison.OrdinalIgnoreCase)).ThenBy(p => p.Value.Length).Take(8))
        {
            var result = new C.Button { Content = pair.Value + " · " + pair.Key, Margin = new(0,3,0,0) };
            result.Click += (_, _) => Choose(new(pair.Key, pair.Value));
            results.Children.Add(result);
        }
        if (results.Children.Count == 0)
            results.Children.Add(new C.TextBlock { Text = names.Count == 0 ? "Spell catalog unavailable" : "No matching effects" });
    }
}
