using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

internal partial class OverlayButtonEditor
{
    private Func<bool>? flushButtonEdit;
    internal bool FlushButtonEdit() => flushButtonEdit?.Invoke() ?? true;

    // Only an existing placement has an identity we can update. New buttons,
    // links and independent copies still require an explicit placement choice.
    private Action EnableAutoSave(Action save, C.DockPanel footer, C.Button done, C.Button? remove)
    {
        var timer = new W.Threading.DispatcherTimer();
        bool pending = false;
        var feedback = new C.TextBlock { Margin = new(8,0,8,0), VerticalAlignment = W.VerticalAlignment.Center };
        W.Automation.AutomationProperties.SetLiveSetting(feedback, W.Automation.AutomationLiveSetting.Polite);
        feedback.SetResourceReference(C.TextBlock.ForegroundProperty, "Accent");
        var discard = Button("Discard unsaved", () =>
        {
            pending = false;
            Close();
        });
        discard.Visibility = W.Visibility.Collapsed;
        discard.Margin = new(0,0,6,0);
        C.DockPanel.SetDock(discard, C.Dock.Right);
        footer.Children.Add(discard);
        C.DockPanel.SetDock(feedback, C.Dock.Right);
        footer.Children.Add(feedback);

        void Blocked(bool failed)
        {
            if (remove != null) remove.IsEnabled = !failed;
            discard.Visibility = failed ? W.Visibility.Visible : W.Visibility.Collapsed;
            done.Content = failed ? "Retry" : "Done";
            NameControl(done, (string)done.Content);
        }
        bool Flush()
        {
            if (!pending) return true;
            timer.Stop();
            try { save(); }
            catch (Exception error)
            {
                feedback.Text = "";
                Error(error.Message);
                Blocked(true);
                return false;
            }
            pending = false;
            Blocked(false);
            Error("");
            feedback.Text = "Saved";
            timer.Interval = TimeSpan.FromSeconds(2);
            if (IsLoaded) timer.Start();
            return true;
        }
        flushButtonEdit = Flush;
        void Changed()
        {
            pending = true;
            Blocked(false);
            feedback.Text = "Saving…";
            timer.Stop();
            timer.Interval = ActionEditor.AutoSaveDelay;
            if (IsLoaded) timer.Start();
        }
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (pending) Flush();
            else feedback.Text = "";
        };
        Closing += (_, e) =>
        {
            // A hidden or closed owner can no longer accept a placement edit.
            if (IsLoaded && Owner is not { IsVisible: false } && !Flush()) e.Cancel = true;
        };
        Closed += (_, _) =>
        {
            timer.Stop();
            flushButtonEdit = null;
        };
        return Changed;
    }
}
