using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

// Keep real observations in the inspector, outside the sample viewbox. The
// view never interprets a state as permission to send or schedules a retry.
internal sealed class ActionDiagnosis : C.Border
{
    private readonly C.TextBlock summary = new() { FontSize = 12, TextWrapping = W.TextWrapping.Wrap };
    public ActionDiagnosis()
    {
        Child = summary;
        CornerRadius = new(6);
        Padding = new(10,8,10,8);
        Margin = new(0,0,0,10);
        Visibility = W.Visibility.Collapsed;
    }
    internal string Text => summary.Text;
    internal void Show(string? explanation, bool warning = false)
    {
        var message = string.IsNullOrWhiteSpace(explanation) ? "" : "In game · " + explanation;
        if (summary.Text == message && Tag is bool previous && previous == warning) return;
        Tag = warning;
        summary.Text = message;
        W.Automation.AutomationProperties.SetName(this, message);
        SetResourceReference(BackgroundProperty, warning ? "WarningSurface" : "Field");
        summary.SetResourceReference(C.TextBlock.ForegroundProperty, warning ? "WarningText" : "Muted");
        Visibility = message.Length > 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
    }
}
