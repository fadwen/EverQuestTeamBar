# Set up an action dock

An action dock holds saved character columns and shared button groups. Each column can combine spells, AAs, key sequences, Assist and Follow. Existing spell bars become character columns automatically. Team Bar saves a backup beside the overlay file before upgrading it.

1. In **Settings → Memory Reading**, turn on **Enable Spell Bar Data**. Docks and automatic detection need a supported game build.
2. Open **Action Docks**. If you already have a dock, choose **+ New dock**.
3. Check the characters you want in the dock. Their nameplates appear in the order you check them. Use **Add by name** for an offline character who isn't listed.
4. Expand a checked character to enter a **Bar name**. Leave **Any class** checked to show that column for every persona, or check one or more classes to limit when it appears. Your selections and names save automatically.
5. Choose **Next** to create the columns and open **Dock Settings**. Give the whole dock a name and set its visibility, placement, spacing, resource bars and target nameplates. Choose **Show overlays** if your overlays are hidden.
6. Click **+** at the bottom of a character column to [create an action](#create-an-action) or [reuse an existing one](#reuse-an-action). Use **+ Add column** on the right of the preview to add characters later.

![Choosing characters for a new dock](images/dock-first-setup.png)

If you have saved columns, you can also start with **Use a saved column…** before checking any characters. If you leave setup to edit another dock, choose **Resume new dock** to finish later. **Cancel** discards the new dock draft.

![Previewing selected characters before creating a dock](images/dock-first-column.png)

![Dock Settings after adding character columns](images/dock-settings.png)

Once the dock has a character column, the preview uses the same **+** controls as the live pencil editor.

- Click **+** on a free outer edge to start a shared group there. Choose a saved button or create a sequence, Follow, Assist or Invite. Canceling leaves the edge empty.
- Use **+** below a shared group to add a row, beside a row to add a column, or in a gap to fill that slot.
- Each edge with buttons appears beneath the dock name as **Left Dock**, **Top Dock**, **Right Dock** or **Bottom Dock**. Select an edge to highlight its groups in the full preview. Removing its last button hides that row and brings back the edge’s **+**.

## Create an action

![Choose Create New, Use Existing or a group command](images/dock-add-action.png)

Click **+** inside a character column or on a dock edge. Choose **Create New** to build a button or **Use Existing** to [find a saved action](#reuse-an-action). The **Follow me**, **Assist me** and **Invite me** group commands are also available immediately. Open **How EQ hotkeys work** to see the Follow and Assist example socials.

Inside a character column, **Create New** lets you search that character’s memorized spells, AAs and items by name or ID. Clear the search to see all creation options.

| Choose | What to do next |
|---|---|
| **Spell, AA or item** | Choose **Memorized spells**, **Alternate abilities** or **Items** and select an entry. For spells, choose **NPC**, **Player** or **Always visible**. Click **+ Add**. |
| **Display-only tracking** | Choose a memorized spell, AA or item. Leave **Display only · send no key** checked and click **+ Add**. |
| **Key sequence** | Choose recipients, press **+** for each key or targeting step, then choose **Add to bar**. |
| **Follow me** or **Assist me** | Choose a name and icon, then select **Add to bar**. These use your [group command settings](first-button.md#assist-or-follow-the-active-character). |
| **Invite me** | Choose a name and icon, then select **Add to bar**. [How inviting works](first-button.md#invite-your-characters-to-a-group) |

Shared controls offer sequences, Follow, Assist and Invite. Place spells, AAs and items in a character column. If the list is empty, check that the character is in EQ with a persona enabled for that column. You can also record a manual key sequence.

Adding a spell, AA or item opens its settings on the right. A platinum outline and line connect the selected preview button to its settings. Hotkeys use the same highlight inside character columns and along the dock edges. Click a different button in the preview to edit it. Use **+** in the column to add another action.

**Always visible** keeps an action on the dock even without a target. Choose **Do nothing** under **When clicked** for a passive timer. In the action’s settings, change the shortcut or turn **Show cooldown when available** on or off. A green checkmark means the reuse timer has expired. EQ still checks mana, range and other casting requirements.

In **Appearance**, select the size for this column. In Compact view, turn on **Show spell name or alias** to enter an optional alias. Hiding the name keeps the alias saved. Linked placements share that alias, but each placement controls its own size and label visibility.

In **Target effects**, choose whose casts count. Team Bar automatically detects supported effects that cast together and excludes chance bonuses and effects that trigger when a spell fades. Clickable spells stay visible for the chosen target even when the effect is missing. Passive timers can use **Only show while effect is active**. Expand **Alternative spells** and click **+ Add alternative** to search by name or ID. Any one complete alternative counts. The button still casts its original spell.

- **Chaotic Venom VI** — Add the memorized spell to **NPC**. Leave just **Blood of Torrentclaw** or **Nectar of Pain XIII** checked to show its countdown on the button. Clicking still casts Chaotic Venom VI. With both checked, List view shows both timers.
- **Languid Bite Bleed** — Select a slow spell or AA such as **Turgur’s Swarm**. When Team Bar detects that the character owns Languid Bite, **Track on NPC** lets you choose **Slow duration** or **Languid Bite Bleed**. The button still casts the slow. The bleed timer starts only when the bleed lands, regardless of which slow triggered it. **My casts** limits the tracker to the column character. If the passive AA is disabled in EQ, it cannot trigger a new bleed.

Under **When clicked**, choose **Send key press** to configure a shortcut. **Automatic** uses the detected spell gem or hotbar binding. Check the active hotbar page in EQ. For **Manual**, use **Record shortcut** or expand **Choose a key**, select the key and modifiers, and click **Use**. A manual action sends nothing until you set the key. Switching a manual button to **Do nothing** keeps the recorded shortcut for when you turn **Send key press** back on.

New spells, AAs and items send once per click. To repeat, check **Allow repeat on long press** and enter a range of 1–600 seconds. Each cycle picks a fresh delay. Use equal values for a fixed delay. Hold to start, then click again to stop. Turning off repeat keeps your saved range. Existing actions retain their repeat behavior.

Choose **Remove from this column** to detach the placement and keep its saved action.

When a watched effect is missing and **Show cooldown when available** is enabled, a known running timer turns the button gray. List and Compact show **On cooldown** with the remaining time. Narrow Compact buttons shorten the label to **CD**. Icon view shows a gray frame and a short countdown. Hover over the icon for the full time. If the effect is still missing after the cooldown, the button turns red again. Active effects keep their duration.

Clicks and holds on a spell, AA or item are ignored while its cooldown is known to be running, even when you hide the timer. A repeat skips those cycles and keeps its usual interval. You can still click to stop it. **Unknown** means Team Bar cannot verify the timer, so the timer alone will not block a configured shortcut.

## Reuse an action

![Configure a saved button before adding it to a dock](images/dock-configure-saved.png)

Choose **Use Existing** and search by name. Click a saved button to open its configuration. Edit it before linking or copying, or cancel to leave the button and dock unchanged. For saved spells, AAs and items, select a result to review its details and placement options.

**Used in N places** includes saved columns even if they are offline or outside a dock. For buttons it also includes shared controls, button groups and the floating button.

- **Add linked action** shares changes to the name, key, repeat interval and tracking wherever the action is used. Each column keeps its own order, size and compact spell label visibility.
- **Make independent copy** adds a separate action. A copied sequence keeps its recipients and steps. The original keeps its floating button and Team Bar keyboard shortcuts. Follow, Assist and Invite still use the app’s group command settings.
- **Make independent here** separates a linked action already on the dock, keeping its position and size. Choose this **before** editing any linked action. Changes in the dock preview and the live pencil editor save automatically across all linked placements.

[Preview a saved spell](images/dock-reuse.png) · [See the settings for a spell linked to two columns](images/dock-linked.png)

For example, link a spell to use the same tracking settings on two characters. Each column looks up the spell on its own character. If one needs a different manual shortcut, select that placement, choose **Make independent here**, then record the key. A sequence always sends to its configured recipients, even in another character’s column.

To show an effect that comes from a social or a key sequence, edit the sequence in its column, expand **Cooldown and tracked effects** and search for the effect. The timer counts that column character’s casts. For example, a slow button can track a separate bleed.

## Edit a placed action

Click an action in the dock preview, then use the **arrow keys** to select and edit the neighboring button. The settings panel and its highlight follow your selection. **Tab** moves between controls. **Enter** or **Space** opens the focused action. Use **Alt + arrow keys** to reorder an action within the current view. **Delete** on a preview action or character header removes that placement and moves focus to **Undo**. The saved action or column remains available.

**Saving…** and **Saved** appear briefly near the overlay switch. Hotkey edits save after a short pause or immediately when you select another action. If a hotkey can’t be saved, the editor stays open. Correct the highlighted problem, choose **Retry** or select **Discard unsaved** to keep the last saved version.

Click a spell, AA or button in the preview to open its settings on the right. Click a group header to highlight all groups on that edge. Groups stay on the edge where you add them.

- Under **When clicked**, choose **Send key press** and check the detected gem or hotbutton. If another spell triggers the effect you’re watching, check the source shown here. Choose **Manual** to override detection or **Do nothing** for passive tracking. **Show for** controls when a spell appears, including **Always visible** when no target is selected.
- For a sequence, use **Recipients and keys** to choose characters or personas and press **+** for each step. A persona’s own sequence replaces the entire default. **Send only when** checks each recipient’s target before sending. **Advanced · Keyboard shortcuts** changes the shared activation and repeat keys immediately.
- Follow and Assist show the shared command settings and detected keys. Follow runs once and shows whether returning to the previous target is enabled. On **Assist me**, use **Repeat Assist for** to select who participates in repeats. Manual Assist still reaches the whole eligible group. [Run Assist alongside another repeat](first-button.md#assist-or-follow-the-active-character)
- Invite shows its shared settings. It always runs once and has no detected keys. [How inviting works](first-button.md#invite-your-characters-to-a-group)
- For spells, AAs and items, use **Appearance** to change the size in this column. For a sequence, use **Size in this column**. Other copies keep their own sizes. Floating placement and automatic visibility are available in **Action Buttons**.

[View the spell inspector](images/dock-action-spell.png) · [View the sequence inspector](images/dock-action-sequence.png)

In pencil mode, click a hotkey, spell, AA or item to open its settings beside the live dock. Click another button or use the **arrow keys** to change the selection within the dock. The settings window keeps its position and size while the gold outline and line move to your selection. Drag the heading to reposition the window. Choose **Done** to close it and reset its placement. Arrow keys still work normally inside text fields and dropdowns. Moving to another button or closing the editor saves valid changes immediately. If a setting is invalid, correct it or choose **Discard unsaved** before moving on. New buttons still require **Add to bar**.

## Preview and edit the whole dock

Select a dock or character column by name in the **Action Docks** sidebar for a wide preview. The arrow on the right expands or collapses **Dock Settings** or **Column Settings**. Closing the panel keeps your selection highlighted. Click the gear beside a name to select it and open its settings in one step.

The preview includes offline characters and uses sample nameplates and timers. Click the dock name above the preview for dock settings, a character nameplate for column settings, or an action to edit it.

![A sample dock with three character columns, a shared group to the right, and a second group below](images/dock-preview.png)

Choose **Manage saved columns** to edit or permanently delete a saved column. Deleting a column there also removes its placement. To remove a dock, right-click its name in the sidebar and choose **Remove dock…** or select it and press **Delete**. Team Bar asks for confirmation and keeps the saved columns and buttons.

Use **Actual size** to inspect the dock at its configured size and scroll across wide layouts. Choose **Fit to width** to see all the columns together. Zoom and preview filters leave the saved layout and the game's target alone. Selecting a preview tile never sends game input.

**NPC** and **Player** include the actions that stay visible with or without a target. Choose **Always visible** to isolate those spells, AAs and inline buttons. Spells configured for **NPC or player** still require a target and appear in the first two views only.

Click an action to edit it. Drag it to an insertion line or use Alt with the arrow keys to reorder it. Actions hidden by the filter keep their positions. Moving an action visible for both target types can change both previews. You can also drag actions in pencil mode. Choose **List**, **Compact** or **Icon** for the selected placement in the right-hand settings panel. A button without artwork or a symbol keeps its text.

![A sample spell overlay for the fictional character Alder with action groups docked beside and above its current target](images/overlay-editing.png)

The pencil also lets you add shortcuts to the sides of this display. [Edit buttons on a spell overlay](button-groups.md#edit-buttons-on-a-spell-overlay)

## Check a connection or an unavailable action

Click **Reading · Sending** at the top of Team Bar to expand the character list. The counts use detected characters. Offline names remain visible in the list. **Reading** tracks fresh character and target data for Action Docks. **Sending** checks whether the input session includes that character. A window can still update health and target information while its sender is unavailable.

![Example of separate Reading and Sending results for three characters](images/dock-connections.png)

- During death or zoning, Team Bar skips a character it can’t verify. Buttons keep working for the remaining characters. If a repeat is still running, the returning character rejoins at the first step of the next cycle after verification. Missed steps are skipped. Target and persona checks still apply. If the whole input session closes, start the repeat again.
- If a character is missing, finish loading in EQ and choose **Refresh characters**. An idle reader may need a visible dock configured for that character.
- If the sender is **Retrying**, restore the EQ window and let it finish loading. Retries reconnect the sender without repeating a previous click. A blocked sender shows the next step, such as matching Windows permissions or restarting a client with an older input component.
- Expand **Technical details and logs** for the original error and links to **Team logs** and **Action Dock logs**.
- Select a spell, AA or button in the dock preview and check **In game** in the editor. It describes the current configuration and last observations. For a sequence, each recipient can have a different target. Team Bar checks them again when you press the button.
- On the live overlay, hover over an unavailable action for its reason or check the dock status when clicks pass through the window. A rejected click and a disconnected sender are separate problems.

## Remove an action or undo a move

To remove one placement, choose **Remove** in the dock inspector. In the pencil editor, use **Remove from this bar** for a hotkey or **Remove from this column** for a spell, AA or item. Other placements and the saved action remain available. **Undo** above the dock preview restores the latest removal or move in its original order. It also handles a removed column. Use it before making another layout change. Team Bar will refuse to overwrite conflicting changes.

To permanently delete a spell or AA, first remove it from every saved column. Right-click the **Action Docks** tab, choose **Action library…**, select the unused action and confirm **Delete unused action…**. Selecting a spell still in use opens its first column.

For a saved button, check its locations in **Action Buttons**. Remove all dock placements first, including those in saved columns outside a dock. Deleting the button there also removes its keyboard shortcuts, floating button and entries in button groups. Review the confirmation before continuing.

## Arrange columns

Click a nameplate for **Column settings**. Choose a character and an optional name. Under **Show for personas**, choose **Any class** or check one or more classes. Expand **Other classes** to select a class that has not been detected yet. The preview labels offline, disabled and hidden columns so you can edit them while the live dock continues to show only matching characters.

Drag a header to reorder columns. Drag either border to adjust one width. With the nameplate focused, press **Alt + Left/Right** to move or **Ctrl + Left/Right** to resize. Hold **Shift** while resizing with the keyboard for one-unit adjustments.

To detach a column, open **Column settings** and choose **Remove from this dock**. The saved column keeps all its actions. Choose **Undo** to restore it in place. If Undo is no longer available, choose **+ Add column → Existing column**, select the saved column and click **Add to this dock**.

Each saved column belongs to one dock at a time. Under **+ Add column → Existing column**, choose **Move from** to change the placement. Moving the last column out of a dock asks for confirmation. **Duplicate column** keeps the original in place. A duplicate has its own character, personas, width, order and display options. Edits to linked actions apply to both copies.

![Previewing a saved column before moving or duplicating it](images/dock-existing-column.png)

### Editing on the live overlay

Use the pencil to show the vertical **+ Add Column** strip on the right. Choose a saved column to append it. Drag a column by **Drag column** and release on a guide to change the order. Press **Esc** to cancel. The **×** removes a column from the dock and preserves its contents. Each saved column belongs to at most one dock. Choosing one already placed moves it to the new dock.

Each character column has a subtle frame and a small gap from its neighbors. To resize one column, enter pencil mode and drag its **left or right border**. The border highlights on hover and shows a horizontal resize cursor. The opposite edge stays in place. Release to save the new width or press **Esc** to cancel. Each column remembers its own width (260–700). The shared outer resize handle scales the entire dock.

The dock controls placement, scale, locking, shared controls and spacing. New columns use the dock’s nameplate defaults. Existing columns keep their own settings. To follow changes to the dock, check **Use dock nameplate settings** in the column inspector. Uncheck it to customize the two nameplates for just that column.

Each column starts with a bordered character nameplate and a separate rounded class badge, such as **Alder** with **BER**. The nameplate fills pale red for that character's HP, with a thin yellow endurance line above and a thin blue mana line below. Warrior, Monk, Rogue and Berserker hide the mana line. These are the character's own resources, even with no target selected; unavailable readings clear their fills. Hover over the name for resource percentages or over the badge for the full class name. The nameplate follows the bar's theme, and long names shorten with an ellipsis while the badge stays visible. The target nameplate below it shows the target’s name and HP percentage over a pale red health bar. Hover to see a long name in full. If HP is unavailable, the fill clears and **HP —** appears. With no target selected, the plate reads **No target**. Missing characters and inactive personas hide their columns, and remaining columns close the gap.

In **Column settings → Appearance**, turn off **Show HP, mana and endurance on nameplates** to keep just the name and class badge. Turn off **Show target nameplate** to hide the target name and HP together and move the actions up. Reading errors still appear. Both settings default to on. If you previously had separate target settings, the nameplate stays visible when either was on and stays hidden when both were off.

The wider class badge also switches to that character's game window. Click it while the bar is locked to bring a stacked EQ window to the front. This does not require a selected target, spell shortcut, or hotkey-sender connection. The character and game session are checked again before switching. The badge does not switch windows while you are editing the bar; hover over it for feedback if a window cannot be activated.

Select a spell in **Dock preview** and choose its view in the right-hand settings panel. The preview shows a sample green check for spells with cooldown display enabled. On the live dock, the check requires a fresh reading of zero time remaining. A missing or stale reading cannot confirm readiness. EQ still checks range, resources and the target.

- **Spell list** uses the full width of the column.
- **Compact** fits three spells per row. The alias or spell name appears beside the icon, below any timer or status. Long labels end in an ellipsis. The green ready check stays in the upper-right corner of the icon. To hide the label for just that placement, open **Action settings** and clear **Show spell name or alias** under **Appearance**. The full name or alias is still available on hover.
- **Icon only** packs consecutive icons into as many rows as needed to fit the column. Green means active, red means missing, and gray with a countdown means missing and on cooldown. A plain frame means the effect is unconfirmed. A grouped spell turns green only when every required effect is active. For passive timers with **Only show while effect is active** enabled, a partially hidden group keeps a plain frame and counts the hidden parts in its summary.

Hover over a spell to see its name and shortcut. **Icon only** adds a second line with the remaining time or status, such as **Caster unknown** or **1 of 2 active**. A thicker accent frame marks a repeat. In pencil mode, clicking a watched spell opens its settings.

Saved action buttons use **Overlay display** in the main button editor. Floating placement and auto-show options are in **Action Buttons**. To place a saved button inside a character column, click **+** inside that column in the preview or pencil editor and choose **Use existing**. A column’s local display choice takes priority over the button’s default view.

Use **Auto-show for character or persona** in the main saved-button editor to control visibility. No selections means always shown; multiple selections match any selected character, persona or class. A saved button retains its own recipient mappings, even when placed in another character's column. Column visibility is controlled by the bar's character and class selection.

In **Settings → General**, enable **Keep overlays on top only while EverQuest or Team Bar is active**. Other apps can cover your overlays while you work, and overlays in uncovered areas stay visible. Switching back restores their usual stacking. Timers and repeating actions continue while another app is active.

For multiple spells from one click, add a key sequence to the column and give it a keypress row for each spell. Click once to run all its actions. To repeat, check **Allow repeat on long press** under **When clicked** and set the delay. Hold the button to run all its actions repeatedly with a fresh random wait between cycles, until you click that button again or its target checks stop it. Any placement of the same saved button can stop the active repeat. [Add pauses and target checks](first-button.md#add-pauses-and-target-checks) · [Repeat a button until you stop it](first-button.md#repeat-a-button-until-you-stop-it)
