# Set up your first button

Open EverQuest Live from your usual installation. Team Bar finds its windows as they open and ignores EverQuest Beta. With **Screen Detection** enabled, the roster shows characters once they enter the world. In manual mode, choose **Assign characters** to give each Live window a name and class.

Background hotkeys and spell input use each running Live client's installation folder automatically, including custom folders and clients running from different local installations. No fixed installation path is required.

Data readings and input connection are separate. Windows can allow reading a character while denying the access needed by the sender. Connection messages identify loading or minimized windows, access failures, and incompatible input components. Temporary startup failures retry automatically; an older bridge, conflicting input component, or unfinished component load requires attention before reconnecting. A message beginning **Click cancelled** means that particular action was rejected; it does not by itself mean the sender disconnected. Rejected actions are never replayed automatically.

If a button does nothing, try the [Inventory key test](#test-background-input) to check delivery separately from the action’s settings. For rejected dock clicks, reproduce once and keep the newest `.jsonl` file in `%LOCALAPPDATA%\TeamBar\team-bar\profiles\sessions` or `%LOCALAPPDATA%\TeamBar\team-bar\spell-input`. The log records focus changes and detected shortcut mismatches.

Start with one action that already works from the keyboard in EverQuest.

1. Restore your game windows. In Team Bar, open **Action Buttons → Assign characters**.
2. Select **Identify windows** to see which row belongs to each window. Choose the character and current class in each row you want to use, confirm your assignments, and select **Use these assignments**. Update a manual assignment after changing characters, switching personas, or replacing a game window.

![Assign game windows showing numbered windows, character and class selectors, and assignment confirmation](images/assign-characters.png)

3. Open **Buttons → + Add button → Custom button**. In **Recipients and keys**, check **All characters** for a shared sequence, **Any class** for a character default, or expand the character and check a persona. Click **+ → Record key** on that row, then press the key combination to send. You can check multiple rows before recording. A checked row without keys leaves the existing mappings unchanged. Click the recording prompt again to cancel. Click a saved key and choose **Record again** to change it. Uncheck a persona to use the character default again.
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

Once you leave chat, press the shortcut again and release the modifiers to send mapped keys. Holding a key does not start a repeat.

## Assist or follow the active character

1. Connect your characters in **Action Buttons** and enable **Spell Bar Data**. They need to be in the same group and zone on a supported Live build.
2. On each receiving character, put `/assist` or `/follow` on its own line in an EQ social. Assign the hotbutton a unique key and keep its page active. On supported Live builds, Team Bar checks each receiver’s selected hotbar page. You can use the same button on another page for a different action. A key bound to two different slots still conflicts. Use the standard F2–F6 group keys. A single-command social takes priority. EQ runs every line of a multi-line social.
3. Open **Settings → Keyboard Shortcuts** and review **All assist sender** or **All follow sender**. Record a trigger if you want keyboard control. Check the detected name, location and key for each character. Use **Refresh** after saving changes in EQ. If needed, expand **Manual overrides** and record a key for **Any class** or an individual persona. Each command has its own overrides.
4. For a clickable command, choose **Follow me** or **Assist me** from **Buttons → + Add button**. On a dock, use **+ Add action → Create new** or the [live pencil](button-groups.md#edit-buttons-on-a-spell-overlay). You can change the name, icon and placement. Even independent copies use the same group command settings without needing a keyboard trigger. Follow always runs once.
5. With the sender’s EQ window active, click the button or press and release the trigger. For a one-time Assist or Follow, keep that EQ window active while the command runs. Each recipient targets the sender by its own group order unless already targeting that character. Team Bar verifies the selected player before pressing the recipient’s hotbutton. If no usable key is found, that character keeps its current target.

For **Assist me**, open **Repeat Assist for**. All current and future members are included by default. Uncheck your healer to restrict repeats to the remaining checked names across personas. Clear every name for manual use only. A short click on an idle button still assists with the whole eligible group.

Hold **Assist me** or use **Toggle repeat shortcut** to start checking targets at the saved interval. Team Bar rechecks the target of the character who started the repeat, even after you switch to another connected EQ window. It skips matching characters and waits if the leader has no valid player or NPC targeted. If the leader changes targets during selection, the next cycle checks again. Switching to an excluded healer keeps the same leader and leaves the healer out of the repeat.

Leaving the connected EQ windows pauses repeated Assist immediately. It stops after about a second outside EQ or if the original character disconnects. To change leaders, stop the repeat and restart it from the new leader’s EQ window.

Click the repeating button again to stop it. To include your healer for one Assist while it repeats, use **All assist sender** or the saved button’s **Activate shortcut**. A manual Assist uses the currently active character for that one command. The repeat keeps its original leader.

For **All follow sender**, **Return to previous target after Follow** is off by default. To use it, bind **Toggle Last Two Targets** in EQ for each recipient, save the EQ settings and refresh the Follow panel. Team Bar checks the persona’s primary and alternate bindings and skips ambiguous or unsupported keys. It tries to restore a prior living target only after changing targets for Follow, while the sender remains selected. A missing key leaves Follow available. Check the command status for an unconfirmed return. Use a plain follow social to avoid extra target changes.

## Target a group member by name

In a custom button, use **+ → Target group member** on a character or persona row. Select or type the other player’s name, then choose **Done**. For example, add **Target Oak**, then **Record key → Alt + 1**. The recipient uses its own current F2–F6 order and confirms Oak before the pause or next key. The group member must be present in the same zone. If the target cannot be verified, that recipient stops. To edit the name, click the step and choose **Change target**.

## Add pauses and target checks

Click **+ → Record key** on the recipient’s row and press the next key combination. Click a key to set **Pause after** in seconds, change the key, move it to another recipient or remove it. For example, record **Alt + 1**, set its pause to **5**, then record **Alt + 2** and set its pause to **4**. You can enter fractional seconds such as **1.5** or use **0** for no pause. The maximum is 600 seconds per key. Drag keys within a row or use the arrow controls to move each key with its pause.

**Uses default** shows the character’s **Any class** keys and pauses in muted text. Edit them on the **Any class** row. To give a persona its own sequence, check the persona and click **+ → Record key** to record the first key. That sequence replaces the entire default for that persona. The header counts overrides, and unchecking a persona restores the current default.

Both Action Buttons and the dock pencil support **All characters**. For example, record **End** once to descend on every connected character, including characters connected later. Check **Skip the active EQ window** after recording to send only to the other characters. This skips the active character even if they have their own keys. Start the button with a connected EQ window in front. Repeats keep their starting recipients.

Each character runs one sequence. A persona takes priority over **Any class**, followed by a matching **Legacy** class sequence, then **All characters**. Muted steps show inherited keys. Click a legacy key to move it to another recipient or remove it. **Off** means no keys will be sent. Each recorded key or named targeting step counts toward the 24-action limit per button.

Within a sequence, each recipient runs its keypresses in order and waits independently. One character's action pause does not delay another character's next action. A normal click runs the sequence once; a long click starts repeat. Skipped or cancelled actions are not replayed.

**Send only when** checks each recipient’s own target before sending a sequence.

- **Any target** leaves the target unrestricted.
- **Players and player pets** permits players and pets owned by players.
- **NPCs (excluding player pets)** permits NPCs while excluding player pets. This is a target-type check, so it does not distinguish friendly NPCs from hostile NPCs.

For example, an NPC-only DoT button sends nothing to a shaman who has a player or player pet targeted. If a required target cannot be read, that recipient is skipped. Enable **Settings → Memory Reading → Enable Spell Bar Data** to use target filters or **Stop when target changes or dies**.

**Stop when target changes or dies** appears beneath **Send only when** in the same group when you choose players/pets or NPCs. Selecting **Any target** hides this checkbox and its explanation; the saved checkbox preference is retained, so hiding it does not turn off an already enabled stop rule. Choose a filtered target option to change that preference. When enabled, it cancels that recipient's remaining keypresses if its target changes, is lost, or dies, including during a pause. It does not interrupt a spell already casting in EverQuest. A new click is required to start again.

## Repeat a button until you stop it

Hold a sequence, a spell with a shortcut or **Assist me** to repeat it. Follow runs once. **Repeat on long press** sets the minimum and maximum interval in seconds. The default **1 to 2** seconds chooses a new random wait within that range each cycle. Intervals must be at least 1 second and at most 600 seconds; fractional seconds are supported. There is no separate repeat checkbox.

Press and hold the button for **0.6 seconds** to start repeating. Its repeat indicator appears while you are still holding; releasing the mouse leaves it running. Team Bar runs **all** its actions in order. Once every remaining recipient has finished its actions and final action pause, Team Bar waits the chosen repeat interval and starts the next cycle. For a **Spam 1 & 2** button, add rows for **1** and **2**, leave their action pauses at **0**, and set **Repeat on long press** to **1 to 2 seconds**. Both keys run each cycle, followed by the random wait. An ordinary short click still runs both actions only once.

The active button shows that it is repeating. Click that same saved button again to stop, including from another floating, grouped, or spell-overlay placement. You can short-click other buttons while it repeats, including buttons for other characters. Keyboard shortcuts take priority after the current key releases. Repeats wait through group selection and the Assist or Follow command. One [Assist repeat](#assist-or-follow-the-active-character) can run alongside one sequence or spell repeat. Each has its own timer and stop control. With **Stop when target changes or dies** selected, a changed, lost, or dead target stops that recipient's repeat as well, even while another button is running. A stopped recipient needs a new repeat to start again.

With that checkbox off, a repeating sequence whose target does not match **Send only when** waits without sending keys to that recipient. Other recipients continue. When a matching target returns, the waiting recipient restarts its sequence on its next repeat cycle. Brief reading failures are tolerated, but persistent failures or a changed character, process, build, or reading permission stop that recipient. A due **Target group member** step can select a new target; later targeting steps are skipped with the rest of an unmatched cycle. Single clicks do not wait, and repeating dock spells retain their target-change stop behavior.

Saving an interval, opening Team Bar, or reconnecting characters never starts the button automatically. Start it with a new long click or a configured repeat shortcut. Old repeat settings from retired versions remain ignored; an ordinary click still runs those buttons only once.

## Test background input

Open **Settings → Diagnostics**. Pause pass-throughs and repeats. Keep the EQ windows restored and visible, and close chat and other text fields. The test needs Screen Detection and an existing sender connection. If a character is disconnected, select their row for the next step. **Refresh** checks the characters and reads their saved keys again.

1. **Check the key in EQ.** Select a character and press the displayed Inventory key in that character’s game window. Team Bar uses the running installation’s `eqclient.ini` and the current persona’s saved key settings. **I · default** is an inference when the files contain no explicit Inventory assignment. If Inventory stays put, choose **No change** and check **Options → Keys** in EQ before continuing.
2. **Test the sender.** If Inventory opened or closed, select **Yes, it changed**. Return to Team Bar and click **Send** for the named character. This sends one key combination to that window, with no automatic retry. A changed or ambiguous binding, open chat, an unavailable window, or a busy sender blocks the test.
3. **Verify in EQ.** Confirm whether the same window opened or closed again. A sender acknowledgment only confirms the keypress and release. **Passed** requires your confirmation. Choose **Next character** to compare results across windows.

If the test passes but a dock button still fails, check the button’s shortcut and focus when clicking it. **Copy results** provides an anonymous summary of this walkthrough without character names or paths. **Open session logs** opens the current sender’s log folder. Review logs before sharing because they can contain character names and local paths. Nothing is uploaded by the test.
