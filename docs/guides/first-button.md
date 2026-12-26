# Set up your first button

Open EverQuest Live from your usual installation. Team Bar finds its windows as they open and ignores EverQuest Beta. With **Screen Detection** enabled, the roster shows characters once they enter the world. In manual mode, choose **Assign characters** to give each Live window a name and class.

Background hotkeys and spell input use each running Live client's installation folder automatically, including custom folders and clients running from different local installations. No fixed installation path is required.

Data readings and input connection are separate. Windows can allow reading a character while denying the access needed by the sender. Connection messages identify loading or minimized windows, access failures, and incompatible input components. Temporary startup failures retry automatically; an older bridge, conflicting input component, or unfinished component load requires attention before reconnecting. A message beginning **Click cancelled** means that particular action was rejected; it does not by itself mean the sender disconnected. Rejected actions are never replayed automatically.

If a button does nothing, try the [Inventory key test](#test-background-input) to check delivery separately from the action’s settings. For rejected dock clicks, reproduce once and keep the newest `.jsonl` file in `%LOCALAPPDATA%\TeamBar\team-bar\profiles\sessions` or `%LOCALAPPDATA%\TeamBar\team-bar\spell-input`. The log records focus changes and detected shortcut mismatches.

Start with one action that already works from the keyboard in EverQuest.

1. Restore your game windows. In Team Bar, open **Action Buttons → Assign characters**.
2. Select **Identify windows** to see which row belongs to each window. Choose the character and current class in each row you want to use, confirm your assignments, and select **Use these assignments**. Update a manual assignment after changing characters, switching personas, or replacing a game window.

![Assign game windows showing numbered windows, character and class selectors, and assignment confirmation](images/assign-characters.png)

3. Open **Action Buttons → + Add button → Custom button**. Under **When clicked**, check **All characters** for a shared sequence, **Any class** for a character default, or expand the character and check a persona. Click **+ → Record key** on that row, then press the key combination to send. You can check multiple rows before recording. A checked row without keys leaves the existing mappings unchanged. Click the recording prompt again to cancel. Click a saved key and choose **Record again** to change it. Uncheck a persona to use the character default again.
4. Turn on **Show as a floating button** to connect selected characters after the button saves. Team Bar restores floating buttons and nonempty groups on your next launch. With Screen Detection enabled, you can open EQ afterward. Hover the button to review its mappings. Click once to send its sequence.

For a key your keyboard does not have, expand **Choose a key** beneath Record, select the key and modifiers, then click **Use**. This also works when editing a saved step and for Follow/Assist manual overrides. Team Bar's own trigger shortcuts still use recording.

![Action Buttons editor showing the Assist target button with E as the character default and Shift + F for Shaman](images/team-bar-configuration.png)

In the example, **Assist target** sends **Shift + F** when Fellwort is a Shaman and **E** on other personas. You can [use the same saved button in a group](button-groups.md) or turn off its floating display to keep only the grouped placement. Check **Used in N places** before editing a shared button. For a change that should affect only one dock placement, open it in **Action Docks** and choose [Make independent here](spell-overlays.md#reuse-an-action).

## Keyboard control

In **Action Buttons**, select a custom button or **Assist me**, expand **Advanced · Keyboard shortcuts** and record **Activate shortcut** to run it once or **Toggle repeat shortcut** to start and stop repeating it. The button keeps its recipients, pauses, target checks and repeat interval. It can stay in the library with floating display off. Pause saved-button shortcuts to stop a keyboard repeat.

In **Settings → Keyboard Shortcuts**, record a **Switch to character** key for each name. For example, use **Shift+Alt+1** and **Shift+Alt+2**. Switching follows a verified character through persona changes. Use a connected EQ window or Team Bar to trigger shortcuts.

Open **Pass-throughs → Keys** next to **Action Docks**. Turn on **Enable key pass-through** to share key presses and releases from the active EQ window with other included characters. Hold a movement key and tap a second key, then release each independently. Record an optional toggle shortcut here and choose which keys to share.

The **Mouse Sharing** subtab has its own toggle shortcut. **Link Keys and Mouse Sharing** keeps their enabled switches together, including when you use either shortcut. Assigning the same shortcut automatically links them and runs one toggle. Change or clear one shortcut before unlinking. If their states differ when linked, both turn off; you can then enable both with either switch. Character selections and key filters remain separate.

- **All** shares every supported key and its Shift, Ctrl and Alt combinations.
- **White List Only** shares the keys you record with **+ Add key**. Existing settings use this mode. New lists start with the number row.
- **All Except Blacklist** shares every supported combination except those you record with **+ Block key**. Blocking **F** still allows **Shift+F**.

Each client processes input at its own frame rate, so a very short tap can span two game reads. Holding a key keeps it down without generating repeated taps. Modifiers apply to selected combinations. Changing focus, disabling sharing or disconnecting releases shared keys. A stalled receiver drops stale input without replaying it or ending the other connections.

Click a listed combination to remove it. Each list is saved separately when you switch modes. During gameplay, assigned shortcuts take priority over shared keys. The optional overall indicator reads **Key pass-through: enabled** while sharing is on.

The same key filter applies whether chat is open or closed on each character. Keys such as **/**, **R** and **Enter** can open or close chat on the other characters too. **Typing can trigger game actions on characters whose chat is closed.** Turn pass-through off before entering private text or whenever you want to type on just one character.

During zoning, your keyboard and mouse toggle shortcuts still change the switches from a previously connected Live EQ window. Screen Detection must be on. Sharing waits for a ready connection. Keys pressed while disconnected are never replayed.

**Allow toggle even when chat is active** is shared by both toggle shortcuts and lets you turn pass-through on or off while typing. EQ still receives the shortcut, so choose a combination you’re unlikely to type in a message. Other Team Bar shortcuts stay paused in chat. For example, if **Shift+F** is assigned to Follow, typing it in chat shares a capital F when your filter allows it, without triggering Follow.

Select **Show a keyboard icon on each EQ window** to see and edit participation. Click the keyboard to exclude a character from both sending and receiving. Click again to include them. This updates the character checkboxes and leaves the global switch alone. The overall indicator has its own setting.

- Teal means included. A gold up arrow flashes when sending and a blue down arrow flashes when receiving.
- A gray keyboard with an × means excluded. A pause symbol means included while sharing is paused or unavailable.
- Hold for **0.6 seconds** to unlock the icon, then drag it within that character’s visible EQ window or preview. It locks after three idle seconds. Team Bar remembers each character’s position per monitor.
- Icons follow their characters when you swap or resize windows. If another character covers the saved spot, the icon moves out of the way or hides until there’s room. It returns to the saved spot when clear.

The focused game receives the original key normally. While you type in EQ chat, **Shift+F** types a capital F even if it is assigned to Follow. Team Bar checks which control has focus without reading your message. Shortcuts from EQ require **Screen Detection** and a supported Live build. If Team Bar cannot verify text focus, it skips that shortcut.

Once you leave chat, press the shortcut again. Team Bar acts when you release the main key. For example, you can release **F** and keep **Shift** down while the other characters Follow. Holding a key does not start a repeat.

Background characters use the modifiers assigned to their own actions. Holding **Ctrl** on one character still lets a different character use **Alt+6**. A character receiving a conflicting key through pass-through waits for release, as does the active character if you hold a modifier. Release the Windows keys and the mapped action key before sending. A one-time action can time out if the conflict persists. Click again after releasing the key.

## Use EQ hotbar pages in a sequence

In either button editor, choose a character or persona and click **+** to add a step. For example, add **Switch hotbar page** for hotbar 1, page 3, then **Press hotbar button** for hotbar 1, button 5. You can use a recorded key in place of the numbered button.

Once you add a page switch, you can check **Restore original hotbar pages** above the recipients. Team Bar remembers each character’s starting page for each bar named in a switch step. After the last action and its pause, it returns those bars to their starting pages. A repeating button does this each cycle and takes a fresh reading for the next one. If EQ is already on the right page, Team Bar skips that key.

Leave the option off to keep the final page, or add another **Switch hotbar page** step for a fixed destination such as page 1. Existing buttons keep their saved steps and have automatic return off by default. If you cancel a sequence before it finishes or the character disconnects, check the current page before starting again. Team Bar stops sending keys when you cancel.

Team Bar reads each recipient’s own saved EQ settings. Assign shortcuts in EQ for the pages you need to switch to. Several bars can use the same page keys. For example, if Shift+2 opens page 2 on every bar, one switch step sends Shift+2 and checks the bar you selected. A return step also affects every bar bound to that key. Give each numbered button you want to press a unique shortcut. An already selected page needs no shortcut. Enable **Spell Bar Data** on a supported Live client. Team Bar checks the route before moving, waits for EQ to confirm each page and checks it again before the next key. If the original page is still selected and the same shortcut is available, Team Bar retries the page key once. If a shortcut is missing, a page changes unexpectedly or the second attempt fails, that character’s sequence stops. Check the current page before trying again.

### When you press several buttons quickly

If you press Follow, Selo and Invis in quick succession, Team Bar waits for Follow to finish. Each character runs Selo before Invis. If Selo switches pages and has **Restore original hotbar pages** enabled, its return must be confirmed before Invis can use that character’s bar. A page switch in progress also finishes before Follow or Assist starts. Clicking the same one-shot button again while it runs does not queue a second copy. A queued click that has waited ten seconds to start expires.

If a return fails, check the affected bar’s page in EQ before pressing the button again. Select the intended page yourself if needed. Team Bar reads the saved EQ bindings again on the next request. **Refresh** in Keyboard Shortcuts updates the displayed detection. A manual override sends its recorded key directly, so check what that key does on the selected page.

## Assist or follow the active character

1. Connect your characters in **Action Buttons** and enable **Spell Bar Data**. They need to be in the same group and zone on a supported Live build.
2. Keep the standard F2–F6 group keys. Optional EQ hotbuttons let you run a social with extra lines. Without a mapped hotkey, Team Bar types `/follow` or `/assist` and presses Enter on that character. Automatic typing requires **Screen Detection**, **Spell Bar Data** and an empty, closed chat. An unreadable or conflicting binding needs review.
3. Open **Settings → Keyboard Shortcuts** and review **All assist sender** or **All follow sender**. Record a trigger if you want keyboard control. Check the detected name, location and key for each character. Use **Refresh** after saving changes in EQ. If needed, expand **Manual overrides** and record a key for **Any class** or an individual persona. Each command has its own overrides.
4. For a clickable command, choose **Follow me** or **Assist me** from **Action Buttons → + Add button**. In the dock preview or [live pencil editor](button-groups.md#edit-buttons-on-a-spell-overlay), click **+** and pick either group command directly. You can change the name and icon. Even independent copies use the same group command settings without needing a keyboard trigger. Follow always runs once.
5. With the sender’s EQ window active, click the button or press and release the trigger. Keep that window active while a one-time command runs. Each recipient uses its own group order to target the sender if needed. Team Bar confirms the sender is targeted before using the hotkey or typing the command.

### How EQ hotkeys work

Put the command on its own line in an EQ social. Place the social on a hotbar and assign a unique key to the slot. If you have several options, Team Bar prefers a single-command social.

![A Follow social with /follow on its own line](images/eq-social-follow.png)

**A mapped key runs every line.** In this Assist example, EQ also turns on attack and tries to use Ceremonial Bloodletting. Those extra lines are optional and specific to this character. Automatic typing sends only `/assist` and Enter.

![An Assist social with /assist, /attack on and /disc Ceremonial Bloodletting](images/eq-social-assist.png)

If the social is on the current page, no page shortcut is needed. To switch pages automatically, assign keys for the social’s page and the original page. All bars sharing a page shortcut respond. Team Bar checks the page before pressing the social and restores it when safe. Manual overrides send the recorded key directly.

Switching to another connected EQ window can interrupt a one-time command. Team Bar can still return each hotbar it switched to its original page. You can keep running or holding Shift, Ctrl or Alt on the leader while another character switches back. A character who is typing or receiving a conflicting pass-through key waits independently. If you switch directly to the receiving window, release any held keys and mouse buttons there.

Team Bar allows up to four seconds for input conflicts or an unstable page reading to clear. If EQ misses a page key, Team Bar verifies the page and binding before retrying it once. The retry never repeats the social, group targeting or previous-target toggle. If you change the page yourself, Team Bar leaves it alone. Check **Settings → Keyboard Shortcuts** for the result if the page stays put.

Edit **Assist me** and choose a **Repeat Assist leader**. The default, **Character you’re playing**, remembers the last character you selected directly, even before you started another repeat. Click inside an EQ window, click a class badge, or use a character switch shortcut to select the leader for your next Assist. Background key deliveries and toggling Assist leave that selection alone. Until you select a character, Team Bar uses the active EQ window or the window where you started an ongoing button or spell repeat.

Choose a name to use the same leader across personas regardless of which connected EQ window is active. For example, choose **Runa** and include **Fellwort** under **Repeat Assist for**. With **Allow repeat on long press** checked, holding the button from Fellwort’s window has Fellwort assist Runa. A fixed leader must be connected and uniquely detected for the repeat to start.

Under **Repeat Assist for**, choose who receives repeated commands. All current and future members are included by default. Uncheck your healer to restrict repeats to the remaining checked names across personas. Clear every name for manual use only. A short click on an idle button still assists with the whole eligible group. If you click again from the same window for the same leader while that Assist is finishing, Team Bar completes the original command only.

To start checking targets at the saved interval, enable **Allow repeat on long press** and hold **Assist me**. A configured **Toggle repeat shortcut** also works when long press is off. The running button shows the leader’s name. Team Bar rechecks that character’s target even after you switch to another connected EQ window. It skips matching characters and waits if the leader has no valid player or NPC targeted. If the leader changes targets during selection, the next cycle checks again. Switching to an excluded healer keeps the same leader and leaves the healer out of the repeat.

If you change the leader’s target while **Assist me** repeats, Team Bar can keep a second repeating button or spell running. The leader’s protected keys wait for the next Assist check. Each assisted character must acquire the exact new target and pass its normal target filters before its keys resume. The sequence keeps its place and any remaining pause. Characters excluded from repeated Assist keep their own target rules.

Leaving the connected EQ windows pauses repeated Assist immediately. It stops after about a second outside EQ or if the leader disconnects. To change leaders, stop the repeat and change the saved leader or, with the default setting, start it from a different EQ window.

Click the repeating button again to stop it. To include your healer for one Assist while it repeats, use **All assist sender** or the saved button’s **Activate shortcut**. A manual Assist uses the character you’re playing for that one command, even if you set a fixed repeat leader. The repeat keeps its original leader.

For **All follow sender**, **Return to previous target after Follow** is off by default. To use it, bind **Toggle Last Two Targets** in EQ for each recipient, save the EQ settings and refresh the Follow panel. Team Bar checks the persona’s primary and alternate bindings and skips ambiguous or unsupported keys. It tries to restore a prior living target only after changing targets for Follow, while the sender remains selected. A missing key leaves Follow available. Check the command status for an unconfirmed return. Use a plain follow social to avoid extra target changes.

## Invite your characters to a group

**Invite me** groups your other connected characters with the character you’re playing. There are no names to set up. Whoever is active sends the invites.

1. Enable **Spell Bar Data** and **Screen Detection**, and connect your characters in **Action Buttons**. Close EQ chat on every character.
2. Choose **Invite me** from **Action Buttons → + Add button**, or pick it when adding an action to a dock. For keyboard control, record a trigger for **Invite all to sender** in **Settings → Keyboard Shortcuts**.
3. From the character who should invite, click the button or press and release the trigger. Keep that window active until the invites are typed. You can then switch to another connected character.

Team Bar follows these steps:

- Characters already in the group are skipped. Characters in another group are reported and stay there.
- Each remaining character with a target presses Escape to clear it. If the target is still selected, they press it once more. Escape can also close an open EQ window. A character whose target can’t be cleared isn’t invited, because `/invite` would invite that target instead.
- The active character types `/invite` with each name and keeps their own target.
- About a second after their own invite, each character presses their EQ **Invite/Follow** key to accept. Anyone who hasn’t joined presses it again each second, up to five times in total. A character with open chat or an unsent draft waits briefly and is then skipped, so the key never types into it.
- The status names anyone who didn’t join and why. If the group has fewer free places than you have characters, the rest are named as not invited.

The Invite/Follow key is Ctrl+I unless you changed it in EQ. Team Bar reads each character’s saved key. If it is cleared or shared with another action, that character types `/invite` instead, up to three times.

If you switch to another program or an unconnected window, Team Bar stops and names the characters who haven’t joined yet. If you leave the inviting window before every invite is typed, the characters already invited can still accept.

Team Bar’s other buttons and repeats wait until the invite finishes, so they can’t select a target for a character who is about to accept. This usually takes a few seconds, and up to 25 when characters are slow to join. A button clicked meanwhile waits up to 10 seconds, then expires and needs another click.

Only a group’s leader can invite. Invite always runs once and has no EQ hotkey overrides.

## Target a group member by name

In a custom button, use **+ → Target group member** on a character or persona row. Select or type the other player’s name, then choose **Done**. For example, add **Target Oak**, then **Record key → Alt + 1**. The recipient uses its own current F2–F6 order and confirms Oak before the pause or next key. The group member must be present in the same zone. If the target cannot be verified, that recipient stops. To edit the name, click the step and choose **Change target**.

## Add pauses and target checks

Click **+ → Record key** on the recipient’s row and press the next key combination. Click a key to set **Pause after** in seconds, change the key, move it to another recipient or remove it. For example, record **Alt + 1**, set its pause to **5**, then record **Alt + 2** and set its pause to **4**. You can enter fractional seconds such as **1.5** or use **0** for no pause. The maximum is 600 seconds per key. Drag keys within a row or use the arrow controls to move each key with its pause.

**Uses default** shows the character’s **Any class** keys and pauses in muted text. Edit them on the **Any class** row. To give a persona its own sequence, check the persona and click **+ → Record key** to record the first key. That sequence replaces the entire default for that persona. The header counts overrides, and unchecking a persona restores the current default.

Both Action Buttons and the dock pencil support **All characters**. For example, record **End** once to descend on every connected character, including characters connected later. Check **Skip the active EQ window** after recording to send only to the other characters. This skips the active character even if they have their own keys. Start the button with a connected EQ window in front. Repeats keep their starting recipients.

Each character runs one sequence. A persona takes priority over **Any class**, followed by a matching **Legacy** class sequence, then **All characters**. Muted steps show inherited keys. Click a legacy key to move it to another recipient or remove it. **Off** means no keys will be sent. Each recorded key or named targeting step counts toward the 24-action limit per button.

Within a sequence, each recipient runs its keypresses in order and waits independently. One character's action pause does not delay another character's next action. A click runs the sequence once. Holding starts repeat only if you enabled it. Skipped or cancelled actions are not replayed.

**Send only when** checks each recipient’s own target before sending a sequence.

- **Any target** leaves the target unrestricted.
- **Players and player pets** permits players and pets owned by players.
- **NPCs (excluding player pets)** permits NPCs while excluding player pets. This is a target-type check, so it does not distinguish friendly NPCs from hostile NPCs.

For example, an NPC-only DoT button sends nothing to a shaman who has a player or player pet targeted. If a required target cannot be read, that recipient is skipped. Enable **Settings → Memory Reading → Enable Spell Bar Data** to use target filters or **Stop when target changes or dies**.

**Stop when target changes or dies** appears beneath **Send only when** in the same group when you choose players/pets or NPCs. Selecting **Any target** hides this checkbox and its explanation; the saved checkbox preference is retained, so hiding it does not turn off an already enabled stop rule. Choose a filtered target option to change that preference. When enabled, it cancels that recipient's remaining keypresses if its target changes, is lost, or dies, including during a pause. A target change confirmed by [repeated Assist](#assist-or-follow-the-active-character) can keep an eligible repeat running. It does not interrupt a spell already casting in EverQuest. A new click is required to start again.

## Repeat a button until you stop it

Open a saved button in [Action Buttons](images/action-button-settings.png) or the [pencil editor](images/action-button-pencil.png). Under **When clicked**, check **Allow repeat on long press**. New sequences, **Assist me**, spells, AAs and items start with this off. **Follow me** always runs once. Existing buttons keep their behavior. Turning long press off keeps the interval and any separate **Toggle repeat shortcut**.

**Repeat every** sets the minimum and maximum interval in seconds. The default **1 to 2** seconds chooses a new random wait within that range each cycle. Intervals must be at least 1 second and at most 600 seconds. Fractional seconds are supported.

Press and hold the button for **0.6 seconds** to start repeating. The indicator appears while you are still holding. Releasing the mouse leaves it running. Team Bar runs **all** its actions in order. Once every remaining recipient has finished its actions and final action pause, Team Bar waits the chosen repeat interval and starts the next cycle. For a **Spam 1 & 2** button, add rows for **1** and **2**, leave their action pauses at **0**, and set **Repeat every** to **1 to 2 seconds**. Both keys run each cycle, followed by the random wait. An ordinary short click still runs both actions only once.

The active button shows that it is repeating. Click that same saved button again to stop, including from another floating, grouped, or spell-overlay placement. You can short-click other buttons while it repeats, including buttons for other characters. Keyboard shortcuts take priority after the current key releases. Repeats wait through group selection and the Assist or Follow command. One [Assist repeat](#assist-or-follow-the-active-character) can run alongside one sequence or spell repeat. Each has its own timer and stop control. With **Stop when target changes or dies** selected, a lost or dead target still stops that recipient’s repeat. So does a target change outside a confirmed repeated Assist. A stopped recipient needs a new repeat to start again.

With that checkbox off, a repeating sequence whose target does not match **Send only when** waits without sending keys to that recipient. Other recipients continue. When a matching target returns, the waiting recipient restarts its sequence on its next repeat cycle. Brief reading failures are tolerated, but persistent failures or a changed character, process, build, or reading permission stop that recipient. A due **Target group member** step can select a new target; later targeting steps are skipped with the rest of an unmatched cycle. Single clicks do not wait, and repeating dock spells stop on target changes outside a confirmed repeated Assist.

Saving an interval, opening Team Bar, or reconnecting characters never starts the button automatically. Start it with an enabled long press or a configured repeat shortcut. An ordinary click still runs an idle button once.

## Test background input

Open **Settings → Diagnostics → Inventory key test**. Pause pass-throughs and repeats. Keep the EQ windows restored and visible, and close chat and other text fields. The test needs Screen Detection and an existing sender connection. If a character is disconnected, select their row for the next step. **Refresh** checks the characters and reads their saved keys again.

1. **Check the key in EQ.** Select a character and press the displayed Inventory key in that character’s game window. Team Bar uses the running installation’s `eqclient.ini` and the current persona’s saved key settings. **I · default** is an inference when the files contain no explicit Inventory assignment. If Inventory stays put, choose **No change** and check **Options → Keys** in EQ before continuing.
2. **Test the sender.** If Inventory opened or closed, select **Yes, it changed**. Return to Team Bar and click **Send** for the named character. This sends one key combination to that window, with no automatic retry. A changed or ambiguous binding, open chat, an unavailable window, or a busy sender blocks the test.
3. **Verify in EQ.** Confirm whether the same window opened or closed again. A sender acknowledgment only confirms the keypress and release. **Passed** requires your confirmation. Choose **Next character** to compare results across windows.

If the test passes but a dock button still fails, check the button’s shortcut and focus when clicking it. **Copy results** provides an anonymous summary of this walkthrough without character names or paths. **Open session logs** opens the current sender’s log folder. Review logs before sharing because they can contain character names and local paths. Nothing is uploaded by the test.

## Check client performance

Open **Settings → Diagnostics → Performance** to compare detected EQ clients, including clients without a connected sender. Team Bar reads Windows counters every two seconds while this tab is visible. CPU shows the share of total processor capacity since the previous reading. Allow two readings for the first percentage.

**Resident RAM** shows memory currently held in physical RAM. **Private** shows memory committed exclusively to the client. The smaller numbers show the change since monitoring started. Leaving the tab or minimizing Team Bar stops monitoring and resets this comparison.

Click **Refresh memory** beside one character or **Refresh memory for all** to ask Windows to trim the available clients’ resident memory once. Each row reports the immediate result separately from the live readings.

Try this out of combat. EQ may briefly stutter and the RAM reading can climb again as EQ reuses data. A refresh leaves private allocations intact and cannot fix a memory leak. Team Bar never schedules automatic trims.
