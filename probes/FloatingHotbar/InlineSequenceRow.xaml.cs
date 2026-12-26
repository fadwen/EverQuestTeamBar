using System.Windows.Automation;
using System.Windows.Data;
using Binding = System.Windows.Data.Binding;
using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class InlineSequenceRow : C.UserControl
{
    internal RecipientChoice Recipient { get; }
    internal RuleRow[] Actions { get; }
    internal bool HasTextStep { get; }
    private readonly bool hasSequence;
    internal RuleRow? Editing { get; private set; }
    internal event Action<InlineSequenceRow>? OpeningDetails;

    internal InlineSequenceRow(RecipientChoice recipient, string label, RuleRow[] actions, string status, RuleRow[] inherited)
    {
        InitializeComponent();
        Recipient = recipient;
        Actions = actions;
        EnabledKey.Content = label;
        AutomationProperties.SetName(EnabledKey, recipient.Label);
        SequenceStatus.Text = status;
        if (actions.Length > 0 && status.Length > 0)
        {
            SequenceStatus.SetResourceReference(ForegroundProperty, "Accent");
            SequenceStatus.FontWeight = W.FontWeights.SemiBold;
        }
        var display = actions.Length == 0 ? inherited : actions;
        hasSequence = display.Length > 0;
        for (int i = 0; i < display.Length; i++)
        {
            var row = display[i];
            if (i > 0)
            {
                var arrow = new C.TextBlock { Text = "→", VerticalAlignment = W.VerticalAlignment.Center,
                    Margin = new(0, 0, 5, 0) };
                arrow.SetResourceReference(ForegroundProperty, "Muted");
                Steps.Children.Insert(Steps.Children.IndexOf(Add), arrow);
            }
            var key = new C.TextBlock { FontWeight = actions.Length == 0 ? W.FontWeights.Normal : W.FontWeights.SemiBold };
            var typed = TypeTextStep.Parse(row.Chord);
            C.Panel content;
            if (typed is null)
            {
                content = new C.StackPanel { Orientation = C.Orientation.Horizontal };
                key.SetBinding(C.TextBlock.TextProperty, new Binding(nameof(RuleRow.Chord)) { Source = row, Mode = BindingMode.OneWay });
            }
            else
            {
                // Keep the Enter suffix and any pause visible in narrow docks.
                HasTextStep = true;
                key.Text = typed.Summary;
                key.TextWrapping = W.TextWrapping.Wrap;
                content = new C.WrapPanel { MaxWidth = 220 };
                SizeChanged += (_, _) => content.MaxWidth = Math.Clamp(ActualWidth - EnabledKey.ActualWidth - 48, 60, 220);
            }
            var tip = typed is null ? null : new C.TextBlock
            {
                Text = typed.Text + (typed.PressEnter ? "\nThen press Enter" : "\nType only"),
                MaxWidth = 340, TextWrapping = W.TextWrapping.Wrap
            };
            var pause = new C.TextBlock { FontSize = 12, VerticalAlignment = W.VerticalAlignment.Center };
            pause.SetBinding(C.TextBlock.TextProperty, new Binding(nameof(RuleRow.PauseLabel)) { Source = row, Mode = BindingMode.OneWay });
            content.Children.Add(key); content.Children.Add(pause);
            if (actions.Length == 0)
            {
                key.SetResourceReference(ForegroundProperty, "Muted");
                pause.SetResourceReference(ForegroundProperty, "Muted");
                var preview = new C.Border { Child = content, IsHitTestVisible = tip is not null, ToolTip = tip,
                    MinWidth = 36, MinHeight = 30, Padding = new(9, 4, 9, 4), Margin = new(0, 2, 5, 2),
                    BorderThickness = new(1), CornerRadius = new(7) };
                content.HorizontalAlignment = W.HorizontalAlignment.Center;
                content.VerticalAlignment = W.VerticalAlignment.Center;
                preview.SetResourceReference(C.Border.BackgroundProperty, "Field");
                preview.SetResourceReference(C.Border.BorderBrushProperty, "PanelLine");
                Steps.Children.Insert(Steps.Children.IndexOf(Add), preview);
                continue;
            }
            var button = new C.Button { Content = content, DataContext = row, MinWidth = 36, MinHeight = 30,
                Padding = new(9, 4, 9, 4), ToolTip = tip is null ? "Edit step or pause. Drag to reorder." : tip };
            button.SetResourceReference(ForegroundProperty, "KeyText");
            button.SetResourceReference(BackgroundProperty, "KeySurface");
            button.SetResourceReference(BorderBrushProperty, "KeyBorder");
            AutomationProperties.SetName(button, $"Edit {recipient.Label} step {i + 1}");
            button.Click += (_, _) => Edit(row);
            var border = new C.Border { Child = button, Name = "MappingRule", DataContext = row,
                Margin = new(0, 2, 5, 2), CornerRadius = new(8) };
            border.SetResourceReference(StyleProperty, "SequenceStepBorder");
            Steps.Children.Insert(Steps.Children.IndexOf(Add), border);
        }
        ChooseKey.Current = () => Editing?.Chord;
        ChooseKey.Label = $"the selected {recipient.Label} step"; NewKeyChoice.Label = $"a new {recipient.Label} step";
        NewPage.Click += (_, _) => ChooseHotbar(page: true);
        NewHotbarButton.Click += (_, _) => ChooseHotbar(page: false);
        ChangeHotbar.Click += (_, _) => ChooseHotbar(Editing is { } step && HotbarPageStep.Parse(step.Chord) is not null);
        CancelHotbar.Click += (_, _) => CloseDetails();
        CancelText.Click += (_, _) => CloseDetails();
        TextEntry.TextChanged += (_, _) => ValidateText();
        PressEnter.Checked += (_, _) => ValidateText();
        PressEnter.Unchecked += (_, _) => ValidateText();
        // A single-line WPF text box silently drops everything after a pasted
        // newline. Never turn part of a paste into a command with Enter enabled.
        W.DataObject.AddPastingHandler(TextEntry, (_, e) =>
        {
            if (e.DataObject.GetData(W.DataFormats.UnicodeText) is not string value || value.IndexOfAny(['\r', '\n']) < 0) return;
            e.CancelCommand();
            TextProblem.Text = "Paste one line at a time.";
            TextProblem.Visibility = W.Visibility.Visible;
        });
        Done.Click += (_, _) => CloseDetails();
        Cancel.Click += (_, _) => CloseDetails();
    }

    internal void ShowAddKey(bool show)
    {
        EnabledKey.IsChecked = show;
        Add.Visibility = show ? W.Visibility.Visible : W.Visibility.Collapsed;
        SequenceStatus.Visibility = SequenceStatus.Text.Length == 0 || (show && !hasSequence)
            ? W.Visibility.Collapsed : W.Visibility.Visible;
    }

    internal void Edit(RuleRow row)
    {
        if (Editing == row && Picker.Visibility != W.Visibility.Visible) { CloseDetails(); return; }
        CloseDetails();
        OpeningDetails?.Invoke(this);
        Editing = row;
        Retarget.Visibility = MemberTarget.Name(row.Chord) is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        Earlier.IsEnabled = row != Actions.First();
        Later.IsEnabled = row != Actions.Last();
        Pause.SetBinding(C.TextBox.TextProperty, new Binding(nameof(RuleRow.PauseSeconds))
            { Source = row, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        Picker.Visibility = W.Visibility.Collapsed;
        bool page = HotbarPageStep.Parse(row.Chord) is not null;
        bool hotbar = page || HotbarButtonStep.Parse(row.Chord) is not null;
        bool typing = TypeTextStep.Parse(row.Chord) is not null;
        ChangeHotbar.Content = page ? "Change page" : "Change button";
        ChangeHotbar.Visibility = hotbar ? W.Visibility.Visible : W.Visibility.Collapsed;
        ChangeText.Visibility = typing ? W.Visibility.Visible : W.Visibility.Collapsed;
        Record.Visibility = ChooseKey.Visibility = hotbar || typing ? W.Visibility.Collapsed : W.Visibility.Visible;
        StepTools.Visibility = StepOptions.Visibility = Details.Visibility = W.Visibility.Visible;
        Details.BringIntoView();
    }

    internal string? TextKey { get; private set; }

    internal void ChooseText()
    {
        var step = Editing is null ? null : TypeTextStep.Parse(Editing.Chord);
        TextEntry.Text = step?.Text ?? "";
        PressEnter.IsChecked = step?.PressEnter == true;
        ValidateText();
        NewStep.Visibility = Details.Visibility = W.Visibility.Collapsed;
        TextPicker.Visibility = W.Visibility.Visible;
        TextPicker.BringIntoView();
        TextEntry.Focus();
        TextEntry.SelectAll();
    }

    private void ValidateText()
    {
        string value = TextEntry.Text;
        TextCount.Text = $"{value.Length} / {TypeTextStep.MaxLength}";
        TextProblem.Visibility = W.Visibility.Collapsed;
        TextKey = null;
        try
        {
            if (value.Length != 0) TextKey = new TypeTextStep(value, PressEnter.IsChecked == true).Key;
        }
        catch (InvalidDataException error)
        {
            TextProblem.Text = error.Message;
            TextProblem.Visibility = W.Visibility.Visible;
        }
        UseText.IsEnabled = TextKey is not null;
    }

    internal bool ChoosingPage { get; private set; }

    private void ChooseHotbar(bool page)
    {
        ChoosingPage = page;
        var savedPage = Editing is null ? null : HotbarPageStep.Parse(Editing.Chord);
        var savedButton = Editing is null ? null : HotbarButtonStep.Parse(Editing.Chord);
        HotbarTitle.Text = page ? "Switch hotbar page" : "Press hotbar button";
        HotbarStepLabel.Text = page ? "Page" : "Button";
        AutomationProperties.SetName(HotbarStepNumber, HotbarStepLabel.Text + " number");
        AutomationProperties.SetName(UseHotbar, page ? "Use hotbar page" : "Use hotbar button");
        HotbarHint.Text = page
            ? "A shared EQ key can switch several bars at once. Team Bar confirms the selected bar’s page. Add another switch to return afterward."
            : "Team Bar uses each character’s saved EQ key for this button on the active page. Add a page switch first to select a specific page.";
        HotbarNumber.ItemsSource ??= Enumerable.Range(1, 11);
        HotbarStepNumber.ItemsSource = Enumerable.Range(1, page ? 10 : 12);
        HotbarNumber.SelectedItem = savedPage?.Bar ?? savedButton?.Bar ?? 1;
        HotbarStepNumber.SelectedItem = savedPage?.Page ?? savedButton?.Button ?? 1;
        NewStep.Visibility = Details.Visibility = W.Visibility.Collapsed;
        HotbarPicker.Visibility = W.Visibility.Visible;
        HotbarPicker.BringIntoView();
        HotbarNumber.Focus();
    }

    internal void ChooseDestination(RecipientChoice[] candidates)
    {
        string? label = Editing is { } row ? TypeTextStep.Parse(row.Chord)?.Summary ?? row.Chord : null;
        Prompt.Text = $"Move {label} to";
        Options.ItemsSource = candidates;
        Options.SelectedIndex = -1;
        Confirm.IsEnabled = false;
        StepTools.Visibility = ChooseKey.Visibility = StepOptions.Visibility = W.Visibility.Collapsed;
        Details.Visibility = Picker.Visibility = W.Visibility.Visible;
        Picker.BringIntoView();
        Options.Focus();
    }

    internal void ChooseAction()
    {
        bool expand = NewStep.Visibility != W.Visibility.Visible;
        CloseDetails();
        if (!expand) return;
        OpeningDetails?.Invoke(this);
        NewStep.Visibility = W.Visibility.Visible;
        NewStep.BringIntoView();
    }

    internal void CloseDetails()
    {
        TextPicker.Visibility = HotbarPicker.Visibility = MemberPicker.Visibility = NewStep.Visibility = W.Visibility.Collapsed;
        TextEntry.Clear();
        PressEnter.IsChecked = false;
        Editing = null;
        Details.Visibility = Picker.Visibility = W.Visibility.Collapsed;
        BindingOperations.ClearBinding(Pause, C.TextBox.TextProperty);
    }
}
