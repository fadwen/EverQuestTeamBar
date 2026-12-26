# Team Bar release history

## 0.1.0-beta.46

- Use Invite me to group your connected characters with the character you’re playing. Add it as a button or record a shortcut under Settings → Keyboard Shortcuts → Invite all to sender. It works from any character, including one who isn’t in a group yet.
- Invite skips characters who are already in the group. The others clear their target, accept with their own EQ Invite/Follow key about a second after their invite, and try again if they haven’t joined. Team Bar then names anyone who is missing and why, even if the invite is interrupted.
- Invite requires Screen Detection, Spell Bar Data and clear EQ chat on every character. Characters in another group are reported and stay in that group. Other buttons and repeats wait until it finishes.

## 0.1.0-beta.45

- Close EverQuest and Team Bar before installing this update so Setup can replace the keyboard sender.
- Switch to character shortcuts use Screen Detection to find the current EQ window, even while the sender reconnects. EQ chat still pauses switching.
- Team Bar retries temporary sender failures for automatically detected characters. Reconnecting refreshes keyboard shortcuts and cancels interrupted actions. Press again once connected.
- Settings → Diagnostics → Ignored shortcuts shows up to 20 recent entries. Copy or clear the time, action and reason for each without sharing character names, key combinations or chat text.
- New Action Docks autosave your character choices, bar names and persona filters as you go. Preview the columns in selection order, then choose Next for Dock Settings.
- Select a dock or character column in the sidebar for a wide preview with NPC, Player and Always visible filters. Open settings with the arrow or gear. Remove a column from its settings and use Undo to restore it with its actions intact.
- Click + in a character column or on a dock edge to Create New, Use Existing or choose Follow me or Assist me. Search saved buttons and configure one before linking it or making an independent copy. The preview and pencil editor use the same flow.
- Shared buttons appear under Left Dock, Top Dock, Right Dock or Bottom Dock according to their position. Select an edge to highlight its groups in the full preview. Click a button to edit it. Right-click a dock name in the sidebar to remove the whole dock.
- Create actions from memorized spells, AAs and clickable items in equipment, bags or the Activated Items key ring. Edit hotkeys, spells, AAs and items in the dock preview or live pencil editor. Both autosave. In pencil mode, clicking another button or using the arrow keys moves the gold outline and line while the settings window stays in place. The preview uses a platinum line and lets you reorder actions within a column with Alt + arrows.
- For spells, AAs and items, preview the name, alias and size under Appearance. Choose Send key press for automatic or manual shortcuts, or Do nothing for a passive timer. Returning to Send key press restores a recorded shortcut.
- Team Bar detects supported triggered effects automatically. Choose which timers to track. Clickable spells stay visible when their effects expire. Passive timers can hide until active. Characters with Languid Bite can choose whether a supported slow button tracks the slow or the bleed on the NPC.
- Action Buttons, the dock inspector and the pencil editor group related settings together. Under When clicked, turn on Allow repeat on long press to set the delay for new key sequences, Assist, spells, AAs or items. Existing buttons keep their behavior. Turning off long press preserves your delay and keyboard repeat shortcuts.
- Follow and Assist use each character’s configured key when available, including all lines in a mapped social. Without a hotkey, Team Bar types only /follow or /assist and presses Enter after confirming the sender is targeted.
- Automatic item and AA buttons also prefer a saved EQ shortcut and can type /useitem or /alt activate and press Enter. Automatic commands require Screen Detection, Spell Bar Data and clear EQ chat. Conflicting shortcuts still need review.
- Choose Reuse timer on a saved key sequence to track one character’s spell, AA or item. Floating and docked buttons use the same countdown and green ready check as spells. The timer leaves the recipients and key sequence unchanged.
- Choose + → Type text in either button editor to send up to 200 printable US keyboard characters. Include the leading slash for EQ commands. Press Enter after typing is off by default. Text and automatic commands use faster keystrokes. Other shortcuts keep their usual timing.
- In Screens, choose Custom under Slots to arrange up to six windows per monitor. Drag, resize, or enter exact pixel values, then preview how windows come to the front as you switch focus.
- To choose the master resolution, edit the layout and place the star on the master slot. With Quick Swap off, overlapping slots keep their own sizes for direct clicks. If the master overlaps, all slots keep their own sizes.
- In either custom button editor, add a page switch and select Restore original hotbar pages to return each character’s bars after each run or repeat cycle. Assign the page shortcuts in EQ first.
- Different buttons pressed in quick succession queue in order for each character. Follow and Assist wait for active page switches to finish. Team Bar checks page returns before sending queued buttons and skips stale clicks.
- Open Settings → Diagnostics → Performance to track each EQ client’s uptime, CPU usage and changes in resident RAM and private memory. Readings update every two seconds while the tab is visible.
- Refresh memory for one character or all available clients and compare resident RAM before and after. Refreshes run only when you click. EQ may stutter briefly as it reloads data.

## 0.1.0-beta.44

- **Close EverQuest before installing this update.** The keyboard sender has changed.
- Holding Shift, Ctrl or Alt while playing one character no longer blocks background buttons, spells, repeats, Follow or Assist. A character receiving a conflicting pass-through key waits separately.
- Mirrored mouse arrows refresh automatically when sharing resumes after zoning or a window change. They follow the visible EQ window or its screen layout preview.
- Assist remembers the last character you selected directly, even if another EQ window takes focus before or during a repeat. You can choose a fixed leader for repeated Assist. The running button displays the leader’s name.
- Clicking the same Assist again while it finishes won’t send it twice or show a busy warning. Manual Assist waits for target confirmation only on characters running a repeat.
- When Assist repeats, other repeating buttons and spells can follow a confirmed target change without restarting. Target filters and stop rules for unrelated changes still apply.
- Follow and Assist restore each character’s hotbar independently, even after you switch EQ windows. Running on another character no longer blocks the return. Team Bar waits briefly for conflicting keys, text entry or an unstable page reading.
- If EQ misses a hotbar page change, Team Bar checks the current page and shortcut before retrying once. This also applies to custom page steps. The retry sends only the page key and skips bars that have already switched.

## 0.1.0-beta.43

- When a character dies or zones, buttons and spells keep working for the other verified characters. Shared dock controls can use another available column. A returning character automatically rejoins an active repeat at the start of the next cycle after verification. Missed actions stay skipped and target checks still apply.
- On supported EQ Live builds, automatic Follow and Assist can switch to the social’s hotbar page, confirm it, then restore the original page. Page shortcuts are optional when the social is already visible and can be shared across multiple bars.
- Both button editors let you mix hotbar page changes, numbered buttons and recorded keys. Team Bar checks each character’s saved EQ bindings before switching and waits for the requested page before continuing. It warns you about missing shortcuts or a shared action button key.

## 0.1.0-beta.42

- Updates use a separate installer file for each release so a locked older copy no longer blocks the next download. Team Bar retries brief file access failures. If Windows still denies access to the update cache, the prompt and Settings identify the failed step and offer the official GitHub release page.
- Follow, Assist and All other characters recognize a focused child control inside a connected EQ window. Button errors distinguish focus, connection, character verification and group data problems. Settings → Diagnostics includes the last sender check in Copy results without character names or paths.
- On supported EQ Live builds, automatic Follow, Assist and direct AA shortcuts use each character’s selected hotbar page. A different action on another page can share the same slot. Conflicting key assignments are still skipped.

## 0.1.0-beta.41

- Start an empty Action Dock with Add character column or Add shared controls. See the whole Action Dock in a fitted or actual-size preview and select a nameplate, action or shared control to edit it. Save confirmations fade, while failures stay visible.
- Move a saved column or duplicate it with linked actions. Choose which personas see each column and whether to inherit the dock’s nameplate settings. Offline and hidden columns remain editable.
- Use the mouse or keyboard to reorder actions and columns, resize columns and remove placements. Undo restores a removed column or the previous action order after a move or removal.
- Edit spells, AAs, sequences, Follow and Assist beside the preview. Action Buttons and the live pencil share the relevant controls. See detected shortcuts and their sources, set repeat timing and target checks, and find saved-button shortcuts under Advanced.
- Search spells, AAs and saved actions together. Add a linked action or make an independent copy. See where edits apply and choose Make independent here to separate one placement. Removing it from a dock keeps the saved action.
- Preview NPC, Player and Always visible actions. Use Sample to see no target, offline, hidden persona, cooldown and unavailable input states without changing settings or sending game input.
- Expand Reading and Sending in the header to check each character separately. Select an action or check its dock tooltip to see what’s blocking it and what to do next. A green check only confirms the cooldown has expired.
- Sender connection messages separate temporary delays from Windows access and input component failures. Temporary sender startup failures retry with a bounded delay.
- Use Settings → Diagnostics to compare a manual Inventory keypress with a single background send to one character. Check the detected key, confirm what happened in EQ and copy the results without character names or file paths.
- Keyboard shortcuts take priority over repeats. Assist and Follow finish their group targeting and command before repeating keys resume.
- Repeated Assist keeps the original leader when you switch between connected EQ windows. Choose who joins the repeat. It skips characters already on target and can run alongside one other repeat. Manual Assist still includes the whole eligible group.
- Toggle Keys and Mouse Sharing separately or together while a connected EQ window zones. Sharing waits for the sender to reconnect. Mouse Sharing uses your configured shortcut and on-screen switch, with no fixed Ctrl+Alt+F11 shortcut.

## 0.1.0-beta.40.1

- Keys and Mouse Sharing now share a Pass-throughs tab with separate subtabs.
- Record a toggle shortcut for Mouse Sharing. Optionally link both switches so either toggle or switch controls both. Using the same shortcut automatically links them and sends one toggle; change one shortcut before unlinking. Linking mismatched states turns both off.
- Linked channels stop together when mouse sharing is stopped with Ctrl+Alt+F11 or cannot start. Character selections and key filters stay separate. Both toggle shortcuts use the same optional permission to work while EQ chat is active.
- Diagnostic update for rejected Action Dock clicks. Clearer messages and session logs distinguish an active dock from focus changes and record automatic ability/shortcut mismatches. This does not yet confirm or fix the reported casting failure.
- Adds support for beta patch versions in future update checks. Download this installer directly: release 40 and earlier do not recognize patch versions such as 40.1.

## 0.1.0-beta.40

- Close all EverQuest clients before installing this update.
- New Mouse Sharing tab mirrors left/right clicks and dragging between selected characters without moving your desktop cursor or changing focus. Optional receiving cursors show the shared position. Ctrl+Alt+F11 stops sharing.
- Mouse positions scale to each game window. Arrange matching UI layouts yourself; wheel and middle/side buttons are not shared. Mouse sharing is off by default and independent of Key Pass-through.
- Local input diagnostics now track background mouse delivery and cancellation to help investigate missed input.
- Action Dock configuration keeps the selected button's size selector with its settings in the right-hand panel.
- Automatic spell shortcut detection now includes default bindings for gems 11–14, including Alt+], while respecting saved overrides and conflicting keys.
- Action Docks and their attached controls now stay behind other apps when overlays unpin, including during screen layouts. Existing tray-menu safeguards remain in place.
- Choose keys by name as an alternative to recording for action sequences, spells, and Follow/Assist overrides, including keys missing from your keyboard.
- Repeating action sequences with Stop when target changes or dies off wait for the next matching target instead of ending after a kill. Other recipients keep running; invalid connections or persistent reading failures still stop the affected recipient.
- Thanks to @fadwen for the overlay stacking, key picker, and repeat waiting improvements in PRs #20, #21, and #22.

## 0.1.0-beta.39

- Key Pass-through shares presses and releases, including overlapping holds. A missed shared key no longer disconnects the sender. Close all EQ clients before installing this update.
- Your key filter now applies with chat open or closed, including /, R and Enter. The separate chat sharing option is gone. Turn off pass-through before typing privately or to avoid triggering game actions on characters outside chat.

## 0.1.0-beta.38

- Record shortcuts to activate or repeat saved Action Buttons and switch to a character across personas. The focused game still receives the original keystroke.
- Use the Key Pass-through tab to choose characters and share all supported keys, only your White List, or all except your Blacklist. Optional keyboard icons follow each character’s EQ window or preview. Click to toggle participation or hold and drag to reposition.
- Shortcuts pause in EQ chat by default. Separately opt in to toggling pass-through or sharing keys between active EQ chats using the selected mode. Pass-through logs omit the keys. EQ shortcuts require Screen Detection on a supported Live build and verified focus.

## 0.1.0-beta.37

- Missing spells now turn gray and show a countdown when a known cooldown is visible. They return to red if the effect is still missing when the timer ends.
- Filter Bazaar listings by collectibles your character still needs. Run /outputfile achievements in EQ to refresh progress. Thanks to @fadwen for the collection filter in PR #18.
- Watched spells now recognize Azia, Beza and Caza as equivalent ranks when EQ spell data confirms the match. Thanks to @fadwen for PR #19.

## 0.1.0-beta.36

- Action Buttons and Action Docks replace Hot Keys and Spell Overlays. Team Bar backs up your existing overlay file and carries your settings forward.
- Reuse actions across character columns. Switch between NPC and Player in Dock preview, drag actions to reorder them and choose a List, Compact or Icon view for each button.
- Show or hide character resource bars and target nameplates for a whole dock or individual columns. Compact buttons can show a spell name or alias beside the icon.
- Team Bar can detect shortcuts and cooldowns for memorized spells and alternate abilities on supported EQ Live builds. A green check means the reuse timer has expired. Team Bar skips actions still on cooldown. Some timers are unavailable.
- Use All characters to share a button sequence across your team. You can skip the active EQ window and keep character or persona overrides.
- Floating buttons and groups reconnect automatically when a character becomes available. General UI improvements simplify Settings, Data Collection and Screens.

## 0.1.0-beta.35

- Choose Button view → Icon only on a watched spell to fit more spells in a column. Icons wrap to the available width. Green means active, red means missing, and a plain frame means unconfirmed. Hover for the time or status. Thanks to @fadwen for the design and implementation in PR #15.
- Grouped spells count hidden effects in all views. With Show if missing off, a partial group now shows how many effects are active, such as “1 of 2 active.”
- Each clickable spell now has its own Repeat every setting under When clicked. Set a range for a fresh random delay between repeats or enter the same value twice for a fixed delay. Existing spells keep the 1–2 second default. Hold to repeat and click again to stop.
- Choose Follow me or Assist me from + Add button in Hot Keys or from a spell bar’s pencil picker. Each click runs the matching group command once from the active EQ character. Buttons share EQ hotbutton detection and overrides with Keyboard Shortcuts. A keyboard trigger is optional.
- In either custom button editor, click + and choose Record key or Target group member. Select or type a name. Team Bar uses that recipient’s group order, skips the F-key if already targeted and confirms the player before continuing. If verification fails, that recipient stops. Group actions require a supported Live build, Spell Bar Data and standard F2–F6 group keys.
- Under Settings → Keyboard Shortcuts → All follow sender, optionally turn on Return to previous target after Follow. Team Bar uses each recipient’s saved EQ Toggle Last Two Targets key only when it changed a target and the sender is still selected. Without a usable binding, Follow still runs. Restoration is off by default.
- Floating buttons no longer take keyboard focus from EverQuest when they appear, return after being hidden, or switch in and out of always-on-top mode. Thanks to @fadwen for the fix in PR #17.

## 0.1.0-beta.34

- In Settings → Keyboard Shortcuts, record All assist sender to have connected group members in the same zone assist the active EQ character. Team Bar uses each recipient’s F2–F6 group order, skips targeting if the sender is already selected and verifies the sender before pressing Assist. Requires a supported Live build and spell bar data.
- The Assist grid shows each character’s saved hotbutton and key. Automatic detection looks for /assist on its own line and prefers a plain social. Keep its hotbar page active. EQ runs every line of a multi-line social. Assist has its own character and persona overrides, separate from Follow. Both commands show results in Keyboard Shortcuts without Windows notifications.
- In Hot Keys → Buttons or the spell overlay’s pencil editor, check Any class to set a character default or expand a character to select individual personas. Click + to record each key. Checking a row alone leaves the current sequence active.
- Personas show inherited keys and pauses in muted text. A persona override replaces the entire default sequence. The character header counts overrides when a default is set. Uncheck a persona to restore its default. Both editors offer only characters and personas for new keys. Existing class-wide keys keep working and can be moved or removed.
- Click a key to record it again, adjust its pause, move it or remove it. Drag keys within a row to reorder them with their pauses. In the overlay, select Done to save edits or Add to bar to save a new button.
- Spell overlays request a fresh redraw when a character window returns, the visible columns change, or Team Bar pins the overlay again.
- With focus-based overlay pinning enabled, Team Bar waits until you close the system tray menu or its Window layouts submenu before changing which overlays stay on top.

## 0.1.0-beta.33

- In Settings → General, you can let other apps cover Team Bar overlays. Spell bars, containers and floating controls stay visible wherever they’re unobstructed. They regain their usual stacking when you return to EverQuest or Team Bar. The setting is off by default.
- Settings → Keyboard Shortcuts lets you assign keys to toggle keyboard shortcuts, saved-button shortcuts or spell overlays, and to trigger All follow sender. Shortcuts start empty and support Ctrl, Alt and Shift combinations.
- All follow sender uses the active character as leader. Team Bar selects the leader in the background using each follower’s group order and F2–F6, then verifies the target before sending Follow. Requires a supported Live build, spell bar data, connected characters in the same group and zone, and standard party targeting keys.
- The All follow sender grid shows each detected character’s class, hotbutton name, location and keypress. Under Manual overrides, check Any class to record a character’s default key or expand the character to set individual persona keys. Unchecking a persona restores the character default or automatic EQ detection.
- Team Bar searches saved hotbars for a social with /follow on its own line and a unique keyboard shortcut. Each request checks the active persona’s saved EQ bindings first, then uses installation defaults for unspecified keys. A plain /follow button takes priority. If Team Bar selects a multi-line social, EQ runs every line. Keep the detected page active.

## 0.1.0-beta.32

- Under Screens → EQ UI layouts, preview up to 27 gameplay panels from EQ’s last saved INI, including hotbars, chat, group and target windows. The preview estimates positions using the client size, windowed edge offsets and modern panel centers. Select a panel to check its bounds and clipping. Unsaved moves and skin-specific details may differ.
- Name a layout for a character, persona and screen preset. Team Bar backs up the entire INI. Each named save adds one entry to EQ’s Copy Layout list, either Windowed or the current maximized resolution. Reusing a name adds a version. Use Copy saved layout to EQ to narrow an unchanged older copy to one layout. The active UI and edited copies stay untouched.
- Optional windowed and maximized sync copies gameplay positions into the other mode in the saved layout. Preview both sizes before saving. Assigned layouts load after Apply layout, and synced assignments also load after an explicit End layout restores the original window. Background refreshes, recovery and shutdown never initiate a UI load.
- Team Bar preserves the current on-disk UI before loading and sends `/copylayout` after the game window settles. It verifies the Live build, character, reviewed client size (within one pixel), visible empty chat input and generated command. Input actions stop during loading and do not restart automatically. Changes to input, focus, character or window geometry cancel further loading. An interrupted command may remain in chat unsubmitted. Check the result in EQ.
- Uses one placement flow for applying, reapplying, switching and rolling back screen layouts. It skips unchanged moves and sizes, restores maximized windows through EQ's restore notification, and refreshes rendering only when the final client size differs from its last established size. Resolution matching can be turned on or off independently of title bars, taskbar overlap, quick swapping and Always on Top. The primary window gets bounded fitting attempts to fill its requested client area while retaining EQ's maximized UI. If EQ refuses the full size, Team Bar reports the smaller native size and retries after a new promotion or changed slot instead of retaining an old fallback across swaps. This also covers reapplying after a manual maximize. Ending a layout restores original positions and sizes, including windows that started maximized.
- Hide Title Bars also suppresses Windows caption rendering on cropped game windows with All screens match master resolution either on or off, preventing captions from appearing inside a slot or spilling onto an adjacent monitor. The prior rendering setting returns when title bars are shown or the layout ends, without removing the game's native window styles.
- Requests a repaint of game client and child UI areas after applying or switching screen layouts, then reconnects live previews after their windows are visible. Bounded startup retries refresh dark, partially black or unobservable pictures without additional resizing, maximize/restore cycles or focus changes. Dark or partially black samples alone never end the layout.
- Adds local screen-picture diagnostics for native windows and previews, including partially black areas, covered or unavailable samples, and redraw/reconnection attempts. Primary-window fitting records the measured frame and game-client area around each placement step. Rejected layout changes record the error and recovery outcome. Settings changes blocked by an open EQ dialog retain the previous settings and explain why. Pixel samples are not treated as proof of a fresh frame, and screenshots are not saved or uploaded.

## 0.1.0-beta.31

- Spell-bar character nameplates show the character's own HP as a pale red fill behind the name and class badge, with a thin yellow endurance line above and a thin blue mana line below. Mana is hidden for classes without it. These readings are independent of the selected target, preserve the existing nameplate height, and clear when unavailable instead of displaying stale values.
- Class badges are twice their previous width. Click a badge to bring that column's verified character window to the foreground, including when game windows are stacked. This works without a selected target or hotkey-sender connection. Editing mode keeps the badge from switching windows, and missing or changed character sessions cannot activate an old window.

## 0.1.0-beta.30

- Brief mismatches between a game's preview image and its window geometry no longer immediately end a screen layout. The existing preview stays in place for up to two seconds while it refreshes; preview clicks and swaps wait for verified coordinates. Preview recovery does not resize the game, and genuine window movement or persistent failures still stop the layout.
- Restores screen-layout windows using their saved position, client size and window state even when removing a title-bar crop makes the game resize again. Maximized windows return to their original monitor before maximizing; fully offscreen saved normal positions recover onto the nearest available screen while preserving their size. Restoration verifies the result, preserves intentional moves made before cleanup, and retains recovery data if a game refuses its original size. Failed overlay cleanup no longer skips restoring the other windows; original stop reasons, cleanup details and failed recovery attempts remain in a bounded local diagnostic history.
- Adds bounded local screen-activity logs with timestamps, build and process identities, reasons for layout changes, and the start/result of native placement, crop, stacking, focus and renderer-refresh requests. When a managed game window disappears or its process exits, a separate snapshot preserves preceding activity, including operations still in progress and the process exit code when available. Minimizing or removing a running window is recorded separately; process-exit observation continues for 30 seconds after a layout ends while Team Bar remains open. Logs are automatic and are not uploaded; timing evidence helps investigate crashes without claiming that a close proves its cause.
- Adds a Collection Depot tab with item names, IDs and quantities from the complete loaded depot. Search filters the view without narrowing exports. Export a versioned JSON file for the DKP website's Collection Sharing importer, which assigns its configured server; depot contents are not uploaded automatically. Closed, loading, stale or unverified readings cannot be exported.
- Adds a Bazaar tab that compares loaded search results with the open Collection Depot on the selected character. It shows each trader's price per item, quantity for sale and current depot stock, with sortable price and stock columns. Enter a depot stock threshold to hide listings where you already have that quantity or more; clear it to show all listings. The filter updates with new readings, and unavailable quantities stay visible as unknown instead of zero. Search and purchases remain in EverQuest; this view does not upload listings or buy items.
- Excludes verified player-owned pets from new selected-target NPC contributions and skips NPC submissions while ownership cannot be verified, retrying on later readings. The Target tab distinguishes Player pet, NPC, and NPC · Ownership unknown, with an explanation on hover. An unavailable ownership check leaves independently valid target, spell-effect and HP readings available. NPC-owned pets remain eligible. This ownership filter applies to selected targets; previously queued or submitted records are unchanged.
- Shares direct Advanced Loot item/NPC associations with a verified observation zone without requiring the corpse to remain present. Corpse matches add optional level details. Entries retained while zoning keep their established source zone. New loot messages in the selected character's log provide a fallback when no matching usable Advanced Loot association exists; old log history and uncertain zone transitions are skipped. Both paths respect the existing Drops sharing choice and send source associations rather than counts or raw log text.
- Captures additional verified inventory and inspected-item details: weight, size, tribute, heroic stats, heal amount, spell damage, clairvoyance and lore-equipped group. Lore-equipped group names come from the same game installation, and augmentation compatibility is shown as slot types. Supported focus effects include their referenced cast-proc spell definitions and readable proc names in descriptions. EQTradeskills and Generic API share extended item details when their receiver advertises support; Generic API also checks support for item effect links. Older receivers keep receiving their existing format, with a destination-specific explanation when details stay local. Previously submitted items need a new observation and website review to acquire these details.
- Connects spell buttons for available characters even when another configured character is offline, and automatically reconnects configured characters after relogging. A returning character can use a newly validated Live game build while other clients still run the previous build. Reconnection requires stable, unambiguous identity readings and a final session check; it never replays interrupted input. Manual assignments, unsupported clients and invalid recipients remain blocked from automatic enrollment.
- Starts Data Collection automatically when enabled, including on Team Bar launch, and keeps it running while Settings is hidden. Existing website-sharing choices remain unchanged. During a collection session, the selected character and game installation are remembered across logouts; a missing or ambiguous character leaves collection waiting instead of switching to someone else. Identity refreshes also detect persona changes without requiring a different game window. Reconnecting clears stale observations, while unchanged character scans preserve viewer history. Reopening waits for any previous upload sender to finish without blocking the interface or leaving contributions paused.
- Distinguishes unsuccessful settings saves from successful saves whose overlay or hotkey refresh failed. Saved changes remain on disk, and the display/input refresh retries automatically without resaving button or spell definitions. New edits can still be saved while a refresh is pending.
- Restores loading and migration of older preferences containing duplicate spellings of retired loop options, while preserving saved permissions and unrelated settings.
- Repeat stops retain a specific explanation, with bounded diagnostics distinguishing target changes, unavailable or stale readings, settings changes and delivery failures.
- Inventory, inspected-item and recipe collection can remain available when only target-window evidence becomes unsupported. Each reader still validates its own code, character identity and stable data; merchant and loot reads retain their target-context requirements.
- Reduces temporary memory during large contribution receipt-history updates and releases retired upload cancellation resources during settings changes, while preserving queued records, receipt limits and destination isolation.

## 0.1.0-beta.29

- Organizes saved spell bars into containers with dedicated character columns inside one frame. Each container shares one settings/pencil/padlock toolbar, placement, scale and outside button groups; inline buttons remain specific to their character column. Existing bars and outside groups migrate automatically.
- Gives each character column a bordered nameplate with a distinct class badge, followed by its target and optional HP bar. The badge shows the class abbreviation and reveals the full class name on hover. Unavailable characters and inactive personas hide their columns, while the remaining columns retain the shared toolbar and outside buttons. Unverified target HP displays as unavailable.
- Pencil mode has one sideways “+ Add Spell Bar” strip at the right edge, with spacing and colors matching the bar. It appends an existing saved bar; temporary insertion guides appear only while dragging to reorder. Editors stay above the strip. Each column has a removal button that preserves its saved configuration; an empty container keeps an add strip and a Done control.
- Character columns have subtle frames, interior padding and small gaps between them. In pencil mode, drag either side border to resize that column independently, with live preview, save on release and Esc to cancel. Moving a container updates all columns together during the drag; container scaling adjusts the whole display together. Columns stay above their shared background during refreshes, resizing and persona changes, with editors above the complete bar.
- Watched spells and inline saved actions support compact layouts with up to three buttons per row or full-width spell-list rows. Compact spell buttons show their icon and status/timer. Spell hover text contains only the name and shortcut, such as “Spell Name  [Alt + 1]”. Watched spells use the same settings from pencil mode and the main editor. Attached action-button editors focus on shortcuts, pauses, repeat timing and target checks; display mode, floating placement and character/persona visibility remain in the main saved-button editor.
- Shared container buttons connect their configured recipients and remember them for automatic reconnection. Disabled containers and unplaced bars do not enroll characters for spell input.
- Button settings group the target filter and stop-on-target-change option together. Selecting Any target hides the checkbox and its explanatory text in both Settings and the overlay editor, retaining its saved preference.
- Corrects the duplicated “API” in the Generic API endpoint label.
- Repeats recover from a confirmed undelivered key without disconnecting the sender or replaying successful recipients. Held-key conflicts wait for release; retries retain target checks, manual-button access, and click-to-stop. Five consecutive delivery failures stop that repeat with a diagnostic instead of disconnecting all controls.
- Restores inventory, inspected-item, recipe, Advanced Loot/NPC-drop, and merchant collection on the current Live client, including installations in custom folders.
- Collection readers now discover supported addresses and field offsets from verified code patterns, like target reading. A new executable fingerprint alone no longer disables them. Unsupported or ambiguous layouts disable only the affected readers, with details on disabled tabs.
- Cross-checks window metadata, record formats, running code and stable reads before accepting collected data. Merchant observations remain local only and include unlimited stock from the open purchase list; limited stock is excluded.
- Recipes read loaded summaries and selected ingredient slots from open containers, including standing tradeskill stations. Loot without a matching corpse retains its local source association without inventing an NPC level or drop zone.

## 0.1.0-beta.28

- Fixed repeats stopping when a background profile operation briefly held the profile migration lock.
- Input uses settings kept in memory, loaded initially and refreshed on saves, deletions, or imports. Repeat checks no longer reopen settings files on every timer tick.
- Brief settings refreshes defer input without disconnecting the sender. Changed or invalid mappings still stop old sequences without automatically restarting them.
- Preserves hold-to-repeat feedback, manual buttons during repeats, custom game folders, and window-layout fixes.

## 0.1.0-beta.27

- Holding a button for 0.6 seconds starts repeat and shows its indicator before mouse release. Releasing leaves the repeat running; a second click stops it.
- Other buttons remain usable during repetition. Manual actions get priority after the current key releases, while each sequence retains its own action pauses and target checks.
- Target-change monitoring continues during other buttons' actions. Stopping a repeat preserves unrelated manual sequences; disconnecting or cancelling clears all pending work.
- Preserves custom game folders, bundled icons, and the existing window-layout fixes.

## 0.1.0-beta.26

- Click a button once to run its actions once, or hold for 0.6 seconds and release to repeat. Click the repeating button again to stop.
- Repeats run every configured action and pause, then wait a fresh random interval before the next cycle. The default interval is 1–2 seconds; custom ranges cannot be faster than one second.
- Running buttons show a repeating indicator across floating buttons and spell bars. Saved buttons retain their target filters and optional target-change cancellation; watched spell rows always stop when their target changes.
- Repetition stops on cancellation, editing, disconnection or unavailable required target data, and never starts automatically on reload or reconnect.
- Includes the pause and player-pet filtering features from beta 25, along with the existing custom-folder and window-layout fixes.

## 0.1.0-beta.25

- Saved buttons can pause between keypresses, with separate timing for each recipient. Configure Pause after in seconds beside each action.
- Added target choices for players and player pets, or NPCs excluding player pets. Each recipient's own target is checked before sending; unavailable or nonmatching targets are skipped.
- Added Stop when target changes or dies to discard remaining actions when that recipient loses or changes its target. This does not interrupt a spell already casting or replay cancelled actions.
- Target checks require Spell Bar Data and use validated readers from the running game's installation. Player-pet ownership is checked independently of NPC faction.
- Preserved the custom-folder sender, bundled icons and release 24 window layout recovery fixes, with new regression checks for sequence timing, cancellation, target guards and saved settings.

## 0.1.0-beta.24

- Fixed layouts ending after EverQuest repeatedly discards a window's caption or edge crop while its position and size are unchanged.
- Each new crop loss gets a bounded repair without resizing the game. Real movement, foreign window shapes, and persistent crop refusal still stop recovery safely.
- Added regression coverage for repeated crop recovery, original frame-policy restoration, and unchanged neighboring windows.

## 0.1.0-beta.23

- Fixed Hide Title Bars rolling back a multi-window layout when EverQuest returns to its native maximized size during caption cropping.
- The maximized game keeps its measured UI size with a title-bar cover, while the other windows still resize to their own slots.
- Added regression coverage for three-window layouts, caption toggles, repeated application, and rejection of unexpected window movement.

## 0.1.0-beta.22

- Fixed target and spell-data readers still requiring the original game folder. Spell bars and their button validation now read the running client's actual Live installation.
- Spell catalogs, target-layout caches, collector capabilities and contribution source files now remain tied to the correct installation when several Live folders are in use.
- Fixed-preview mouse clicks accept validated Live installations in custom folders.
- Release checks now open isolated fixture processes from two custom folders through the app's production readers, preventing the remaining reader restriction from returning.

## 0.1.0-beta.21

- Item and spell icons are included with Team Bar, along with spell-name search. The icon picker works without selecting an EQ folder or keeping EverQuest installed at its original path.
- Game artwork can still be selected as an optional source of newer icons. Missing or unreadable local sheets fall back to the included artwork.
- Installer builds now recheck the packaged app and both native input libraries before compilation, rejecting old custom-folder restrictions and missing bundled icons.

## 0.1.0-beta.20

- Fixed a packaging regression that marked characters in custom Live folders as unavailable for hotkeys. Both the app and input sender now support each running client's installation folder.
- Release checks now exercise custom-folder eligibility in the packaged app and installation validation in both packaged native input libraries.
- Close EverQuest before installing this update so the corrected input bridge can replace the previous version.

## 0.1.0-beta.19

- Untitled buttons with an icon now show just the artwork in the Buttons list.

## 0.1.0-beta.18

- The Buttons window shows each saved icon. Click the icon beside the button name to choose, replace, or clear it using the same gallery as the spell bar.

## 0.1.0-beta.17

- Untitled standalone buttons now have a dotted grip on the left. Drag the grip to save the button’s position, or click its face to use the hotkey.

## 0.1.0-beta.16

- Background hotkeys and spell input now use each running EverQuest Live client's actual local installation folder, including clients running from different folders. The original C:\EverQuest-Live path is no longer required.
- Restart EverQuest after updating if its clients already loaded the previous input bridge.

## 0.1.0-beta.15

- Team Bar uses EverQuest Live for character discovery, Screens, desktop shortcuts, and Data Collection. Opening a Beta client alongside Live no longer adds it to Settings or the collector.
- With only Beta running, the same Live shortcut options are available as when the game is closed.
- Custom Live installations support character discovery and screen layouts. Background hotkeys still require the original `C:\EverQuest-Live` installation path.

## 0.1.0-beta.14

- Team Bar detects EverQuest Live and Beta windows from their local installation folders as clients open and close. Screens can use Live windows from multiple installations.
- With EQ closed, Team Bar can find offline game files through an EverQuest desktop shortcut. Use **Choose EQ shortcut…** in Screens to choose between installations.
- Hot Keys identifies characters from custom Live installations and shows when their folder is unsupported for sending hotkeys.

## 0.1.0-beta.13

- Fixed an “incompatible thumbnail bounds” error that could prevent a Screens layout from applying when Windows included part of a hidden title bar in a game preview.

## 0.1.0-beta.12

- Windows Setup now shows this scrollable release history before installation. You can read it offline when installing Team Bar for the first time or updating from Settings.

## 0.1.0-beta.11

- Drag the Edit shortcuts heading to move the editor. It stays where you put it when the overlay refreshes.
- The editor and the button you clicked glow gold. A gold line connects them while you edit and lets clicks through to the game. If several bars share the same saved button, the pencil marks the copy you clicked.
- Characters now disconnect and reconnect quietly when zoning. You can still check their status in Settings. A controller failure that needs your attention shows one warning.

## 0.1.0-beta.8

- Drag hotkeys within or between overlay groups. A preview follows the pointer, and dotted spaces show where you can drop a button.
- Add a button in any open row or column. Empty spaces above it stay available, and removing the last button in a column collapses it.
- Click a group heading to rename it, or clear the text to hide it. Saved buttons share their name, icon, and recipient shortcuts everywhere you place them.
- Tightened the spacing around hotkeys and aligned the settings, edit, and lock icons. Fixed an error that could prevent adding a button immediately after a drag.

## 0.1.0-beta.7

- This release tested upgrading from beta.6. A skipped update stays available under Settings → General → Updates.

## 0.1.0-beta.6

- Team Bar can check for updates at startup. Choose Download and install to download the installer, verify it, and open Setup.
- Choose Later to dismiss the prompt for the current session, or Skip this version to pause prompts until a newer release. You can still install a skipped version from Settings.

## 0.1.0-beta.5

- Setup asks a running Team Bar to save and exit before replacing its files, including when it is in the system tray. If Team Bar needs your attention, Setup pauses and lets you retry.
