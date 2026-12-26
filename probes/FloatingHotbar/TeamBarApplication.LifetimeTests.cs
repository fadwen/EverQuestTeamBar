using C = System.Windows.Controls;
using F = System.Windows.Forms;
using W = System.Windows;
namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    internal static async Task TestOverlayForeground(Func<Action<nint>, Task> checkVisibility)
    {
        using var host = new TeamBarApplication(W.Application.Current, preferences: new MemoryUserSettingsStore());
        nint foreground = 0;
        host.overlayForegroundWindow = () => foreground;
        Current = host;
        try
        {
            await checkVisibility(window =>
            {
                foreground = window;
                host.SetOverlayFocusPinning(true);
                host.RefreshOverlayTopmost();
            });
        }
        finally { Current = null; }
    }

    private async Task TestSwitchRecovery(DetectedClient client, Action<bool, string> check)
    {
        var name = KeyboardShortcuts.SwitchTo(client.Character.Name);
        var replacement = client with { Window = 834, ProcessId = 778, StartedUtcTicks = 1234 };
        var nextPersona = replacement with { Character = replacement.Character with { ClassId = 8 } };
        check(ReadSwitchSource(778, 834, _ => replacement) == replacement &&
            ReadSwitchSource(778, 834, _ => client) == null &&
            ReadSwitchSource(778, 834, _ => replacement with { UserAssigned = true }) == null,
            "A switch uses the verified foreground EQ process and window even without an input sender.");
        var activations = new List<(nint Window, int Pid)>();
        Task Switch(DetectedClient[] roster, Func<DetectedClient, DetectedClient> verify, bool accept = true)
            => SwitchCharacter(name, () => roster, verify, () => 111, (window, pid) =>
            {
                activations.Add((window, pid));
                return accept;
            });
        check(AppInputSession.Current == null, "The switch test starts with no sender.");
        await Switch([replacement], _ => nextPersona);
        check(activations.SequenceEqual([((nint)834, 778)]) && IgnoredShortcuts.Count == 0,
            "A fresh shortcut can switch to a replacement window across a persona change without a sender.");
        await Switch([client, replacement], c => c);
        await Switch([replacement], _ => client);
        check(activations.Count == 1 && IgnoredShortcuts.Count == 2 &&
            IgnoredShortcuts[0].Contains("verify the destination") && IgnoredShortcuts[1].Contains("Multiple windows"),
            "Ambiguous and stale destinations cannot receive focus and give distinct diagnostics.");
        await Switch([replacement], c => c, false);
        check(activations.Count == 2 && IgnoredShortcuts[0].Contains("Windows could not activate"),
            "A denied foreground request explains why switching failed.");
        int reads = 0;
        await SwitchCharacter(name, () => [replacement], c => c, () => ++reads == 1 ? 111 : 222,
            (_, _) => throw new InvalidOperationException("No switch after focus changed."));
        check(IgnoredShortcuts[0].Contains("Focus changed"), "Changing focus during verification cancels the switch.");
        RecordIgnoredShortcut(name, ShortcutIgnoreReason.Chat);
        RecordIgnoredShortcut(name, ShortcutIgnoreReason.Chat);
        check(IgnoredShortcuts.Count == 5 && IgnoredShortcuts[0].Contains("EQ chat") &&
            IgnoredShortcuts.All(row => !row.Contains(client.Character.Name) && !row.Contains(name)),
            "Ignored shortcut diagnostics suppress immediate duplicates and contain only safe labels.");
        for (int i = 0; i < 24; i++) RecordIgnoredShortcut("button:secret", i % 2 == 0 ?
            ShortcutIgnoreReason.ButtonUnavailable : ShortcutIgnoreReason.ActionBusy);
        check(IgnoredShortcuts.Count == ShortcutHistoryLimit && IgnoredShortcuts.All(row => !row.Contains("secret")),
            "The in-memory shortcut history is bounded and omits button identifiers.");
        ClearIgnoredShortcuts();
        check(IgnoredShortcuts.Count == 0, "Clear removes the shortcut history.");
    }

    internal static async Task TestConnectionNotifications(W.Application app, string profile, LiveSetup live,
        SavedButton[] buttons, IUserSettingsStore preferences, Action<FloatingWorkspace> configure,
        Func<Task> disconnectAndReconnect, Action<bool, string> check)
    {
        var client = live.Identities!.Single();
        var notifications = new List<(string Message, F.ToolTipIcon Icon)>();
        using var host = new TeamBarApplication(app, (file, controller) =>
            new SetupWindow(file, controller, () => new([client], []), reviewOnly: true, userSettings: preferences)
                { ShowActivated = false }, preferences,
            inputBalloon: (_, _, message, icon) => notifications.Add((message, icon)));
        Current = host;
        try
        {
            host.profile = profile;
            host.controller = live.Controller;
            var setup = host.EnsureSetup(profile, live.Controller);
            await host.TestSwitchRecovery(client, check);
            const string follow = "Follow Oak · 1 of 1 hotkeys sent.";
            const string assist = "Assist stopped. Check the connected characters.";
            host.ReportGroup(GroupCommand.Follow, follow);
            host.ReportGroup(GroupCommand.Assist, assist);
            check(notifications.Count == 0 && !setup.IsVisible && setup.StatusText.Text == assist &&
                host.GroupStatus(GroupCommand.Follow) == follow && setup.FollowPanel.CommandStatus.Text == follow &&
                host.GroupStatus(GroupCommand.Assist) == assist && setup.AssistPanel.CommandStatus.Text == assist,
                "Follow and Assist keep separate in-app results without opening Settings or requesting a notification.");
            const string issue = "Focus changed. Keep the sending EQ window active and click again.";
            host.RecordSenderCheck("Follow", "dock", 2, false, issue, GroupCommand.Follow);
            check(host.LastGroupButtonCheck!.Contains(issue) && host.LastGroupButtonCheck.Contains("2 connected") &&
                !host.LastGroupButtonCheck.Contains("Oak") && host.GroupStatus(GroupCommand.Follow) == issue &&
                notifications.Count == 0, "Rejected Follow exposes a name-free sender check and updates its panel without a toast.");
            host.RecordSenderCheck("Follow", "dock", 2, true, "Group action requested", GroupCommand.Follow);
            check(host.LastGroupButtonCheck.Contains("Leader verified") && !host.LastGroupButtonCheck.Contains(issue),
                "A later successful sender check replaces a stale rejection without claiming that EQ followed.");

            await disconnectAndReconnect();
            check(notifications.Count == 0 && !setup.IsVisible,
                "Losing and reconnecting characters keeps Settings hidden and sends no Windows notifications.");

            using var memoryOff = GameDataAccess.FixtureScope(false);
            var manual = live with { Identities = [client with { UserAssigned = true }] };
            FloatingWorkspace? workspace = null;
            Task<AppInputSession> StartManual(string log) => AppInputSession.Start(manual, buttons, profile,
                Path.Combine(Path.GetDirectoryName(profile)!, log), preferences, window => { configure(window); workspace = window; });

            var disconnected = await StartManual("disconnect-without-recovery.jsonl");
            workspace!.DisconnectRecoveryFixture();
            check(disconnected.IsClosed && !AppInputSession.HasPendingReconnect && !setup.IsVisible
                && notifications.Count == 0 && setup.StatusText.Text == workspace.LastError,
                "A character disconnect without automatic recovery updates Settings quietly.");

            var failed = await StartManual("controller-failure.jsonl");
            const string failure = "The controller did not acknowledge the tap. Reconnect input controls.";
            using (workspace!.BeginRecoveryActionFixture())
                workspace.InterruptRecoveryFixture(FloatingWorkspace.SenderFailure.TapTimeout);
            check(failed.IsClosed, "A controller failure closes the failed input session.");
            check(notifications.SequenceEqual([(failure, F.ToolTipIcon.Warning)]),
                $"A controller failure emits one Windows warning (observed {notifications.Count}: {string.Join(", ", notifications)}).");
            check(setup.IsVisible, "A controller failure opens Settings.");
        }
        finally
        {
            foreach (var setup in host.setups.Values.ToArray()) setup.CloseForExit();
            Current = null;
        }
    }

    private async Task TestTrayMenuPinning(string fixtureProfile, nint setupWindow, FloatingWorkspace workspace,
        Action<bool, string> check)
    {
        profile = fixtureProfile;
        nint foreground = 0;
        overlayForegroundWindow = () => foreground;
        foreach (bool pinned in new[] { false, true })
        {
            foreground = pinned ? setupWindow : 0;
            RefreshOverlayTopmost();
            check(GameViewStacking.IsTopmost(workspace.Handle) == pinned, "Tray fixture starts in the expected overlay band.");
            try
            {
                // Use the actual tray menu without clicking the desktop or touching EQ.
                menu.Show(new System.Drawing.Point(32, 32));
                foreground = pinned ? 0 : menu.Handle;
                RefreshOverlayTopmost();
                await Task.Delay(300);
                check(menu.Visible && OverlayTopmost == pinned && GameViewStacking.IsTopmost(workspace.Handle) == pinned,
                    $"The tray menu survives focus changes without changing overlay pinning (initially pinned: {pinned}).");
                layoutMenu.ShowDropDown();
                foreground = pinned ? 0 : layoutMenu.DropDown.Handle;
                await Task.Delay(300);
                check(menu.Visible && layoutMenu.DropDown.Visible && OverlayTopmost == pinned &&
                    GameViewStacking.IsTopmost(workspace.Handle) == pinned,
                    "The Window layouts submenu stays open across focus checks with the same overlay order.");
            }
            finally { menu.Close(); }
            foreground = pinned ? 0 : setupWindow;
            await Task.Delay(300);
            check(!menu.Visible && !layoutMenu.DropDown.Visible && OverlayTopmost != pinned &&
                GameViewStacking.IsTopmost(workspace.Handle) != pinned,
                "Closing the menu resumes automatic pinning for the current foreground window.");
        }
    }

    // Shares the existing runtime suite's isolated controller and synthetic clients.
    // Exercise the actual host, close handler, reopen path, and Exit button together.
    internal static async Task TestSettingsLifetime(W.Application app, string profile, string controller,
        DetectedClient client, IUserSettingsStore preferences, AppInputSession session, FloatingWorkspace workspace,
        Action<bool, string> check)
    {
        check(Current is null && SpellOverlayManagerWindow.CurrentManager is null && Backend.WaitForNativeShutdown().IsCompleted,
            "Settings lifetime fixture starts without a product host, spell manager, or native game controller.");
        int created = 0;
        using var host = new TeamBarApplication(app, (selectedProfile, selectedController) =>
        {
            created++;
            return new SetupWindow(selectedProfile, selectedController, () => new([client], []),
                reviewOnly: true, userSettings: preferences) { ShowActivated = false };
        }, preferences: preferences);
        Current = host;
        try
        {
            host.ShowSetup(profile, controller);
            var setup = host.setups[Path.GetFullPath(profile)];
            nint teamBarWindow = new System.Windows.Interop.WindowInteropHelper(setup).Handle;
            host.overlayForegroundWindow = () => teamBarWindow;
            host.SetOverlayFocusPinning(true);
            workspace.TestOverlayPinningDuringRepeat(visible =>
            {
                host.overlayForegroundWindow = () => visible ? teamBarWindow : 0;
                host.RefreshOverlayTopmost();
            }, check);
            await host.TestTrayMenuPinning(profile, teamBarWindow, workspace, check);
            host.SetOverlayFocusPinning(false);
            var originalSharing = preferences.Load().Sharing;
            host.keySharing = originalSharing with { ShowIndicator = true, Enabled = true };
            host.RefreshSharingIndicator();
            check(host.sharingIndicator is { IsVisible: true, Content: C.Border { Child: C.TextBlock { Text: "Key pass-through: enabled" } } },
                "The overall pass-through indicator explicitly shows the enabled state.");
            host.keySharing = originalSharing with { ShowCharacterIcons = true, Enabled = false };
            host.RefreshSharingIndicator();
            check(host.sharingIndicator?.IsVisible == false, "Pausing pass-through hides the overall indicator.");
            preferences.SaveSharing(host.keySharing);
            host.RefreshCharacterIcons();
            var icon = host.characterIcons[client.ProcessId];
            host.ToggleSharingMember(client with { StartedUtcTicks = client.StartedUtcTicks + 1 });
            check(preferences.Load().Sharing.Includes(client.Character.Name), "A stale icon cannot toggle a replacement process.");
            host.ToggleSharingMember(client);
            check(!preferences.Load().Sharing.Includes(client.Character.Name) && !host.keySharing.Enabled &&
                !host.keySharing.Includes(client.Character.Name), "An icon updates saved and live participation while preserving global pause.");
            host.ToggleSharingMember(client);
            check(preferences.Load().Sharing.Includes(client.Character.Name) && ReferenceEquals(session, AppInputSession.Current),
                "Re-enabling a character keeps the existing sender connection.");
            preferences.SaveSharing(originalSharing);
            host.keySharing = originalSharing;
            host.RefreshCharacterIcons();
            check(icon.IsDisposed && host.characterIcons.Count == 0 && host.characterIconTimer is null,
                "Hiding the icons disposes all character overlays and their positioning timer.");
            bool closed = false;
            setup.Closed += (_, _) => closed = true;
            var footer = (W.FrameworkElement)setup.FindName("ApplicationLifetimeFooter");
            var exit = (C.Button)setup.FindName("ExitTeamBarButton");
            check(footer.IsVisible && exit.IsVisible && exit.IsEnabled && exit.ToolTip?.ToString()?.Contains("system tray") == true,
                "Hosted settings expose the close-to-tray explanation and explicit Exit Team Bar action.");
            setup.Close();
            check(!closed && !setup.IsVisible && host.setups.Count == 1 && session.Ready
                && ReferenceEquals(AppInputSession.Current, session),
                "The actual settings close handler hides the window and preserves its active input runtime.");
            host.ShowSetup(profile, controller);
            check(created == 1 && ReferenceEquals(host.setups[Path.GetFullPath(profile)], setup) && setup.IsVisible,
                "Reopening hosted settings reuses the hidden window and its draft state.");
            // This suite uses an external input-free fixture controller, whose Dispose
            // joins synchronously. There is no native cleanup task to delay the click.
            exit.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            check(closed && host.setups.Count == 0 && session.IsClosed && AppInputSession.Current is null,
                "Clicking Exit Team Bar closes hosted settings and stops the application input runtime.");
        }
        finally
        {
            foreach (var setup in host.setups.Values.ToArray()) setup.CloseForExit();
            Current = null;
        }
    }
}
