# Set up an action dock

An action dock holds saved character columns and shared button groups. Each column can combine spells, AAs, key sequences, Assist and Follow. Existing spell bars become character columns automatically. Team Bar saves a backup beside the overlay file before upgrading it.

1. In **Settings → Memory Reading**, turn on **Enable Spell Bar Data**. Docks and automatic detection need a supported game build.
2. Open **Action Docks**. Enter a dock name on the right. If you already have a dock, select it or choose **+ New dock**.
3. Choose **+ Add character column**. Pick a character or enter an offline name. Check the nameplate in the preview, then choose **Add to this dock**.
4. Choose **+ Add action** in the empty column. [Create an action](#create-an-action) or [reuse an existing one](#reuse-an-action). Use **+ Add column** on the right of the preview for each additional character.
5. Select the dock name to adjust placement and nameplates. Choose **Show overlays** if your overlays are hidden.

![Empty dock with two setup choices and an optional dock name](images/dock-first-setup.png)

**+ Add shared controls** lets you start with a sequence, Follow or Assist. The first button goes on the top edge. Select the group header to change its edge. Add at least one character column so the dock has a game window to display alongside. For another group, select the dock name, choose **+ Group**, set **Dock edge**, then choose **+ Button**.

![Previewing the first character before adding the column](images/dock-first-column.png)

## Create an action

![Add an action to a character column with live game data unavailable](images/dock-add-action.png)

In a character column, select **Create new** and type a name in the search box to search saved actions, the spell catalog and any live spells and AAs Team Bar can read. Pick a spell or AA result to review it before adding it. Clear the search to see all creation options.

| Choose | What to do next |
|---|---|
| **Spell or AA** | In **Spells & AAs**, choose **Spell catalog**, **Current target**, **Memorized spells** or **Alternate abilities**. Select the result and section, then click **+ Add**. |
| **Display-only tracking** | Choose an effect or timer in **Spells & AAs**. Leave **Display only · send no key** checked and click **+ Add**. |
| **Key sequence** | Choose recipients, press **+** for each key or targeting step, then choose **Add to bar**. |
| **Follow me** or **Assist me** | Choose a name and icon, then select **Add to bar**. These use your [group command settings](first-button.md#assist-or-follow-the-active-character). |

Shared controls offer sequences, Follow and Assist. Place spells, AAs and display-only tracking in a character column so Team Bar knows whose abilities to read. If live gems or AAs are unavailable, you can still search an installed spell catalog or record a manual sequence. Closing an unfinished editor leaves the dock unchanged.

**Always visible** keeps an action on the dock even without a target. **Display only** means clicking sends no key. For target-based spells, select the target type, whose effects count and which triggered effects to track. In **Action settings**, use **Show cooldown when available** to control the reuse timer separately. A green checkmark means the reuse timer has expired. EQ still checks mana, range and other casting requirements.

Actions added from **Memorized spells** and **Alternate abilities** start with automatic shortcut detection unless you choose display-only tracking. Check the active hotbar page in EQ. Use **Record** for a manual shortcut or social, or expand **Choose a key**, select the key and modifiers, and click **Use**. **Clear** makes a button display only. A short click sends once. Hold to repeat, then click again to stop. Set **Repeat on long press** to a range of 1–600 seconds or use equal values for a fixed delay.

When a watched effect is missing and **Show cooldown when available** is enabled, a known running timer turns the button gray. List and Compact show **On cooldown** with the remaining time. Narrow Compact buttons shorten the label to **CD**. Icon view shows a gray frame and a short countdown. Hover over the icon for the full time. If the effect is still missing after the cooldown, the button turns red again. Active effects keep their duration.

Clicks and holds on a spell or AA are ignored while its cooldown is known to be running, even when you hide the timer. A repeat skips those cycles and keeps its usual interval. You can still click to stop it. **Unknown** means Team Bar cannot verify the timer, so the timer alone will not block a configured shortcut.

## Reuse an action

![A saved action showing its current placement and options to link it or make a copy](images/dock-reuse.png)

Choose **Use existing** and select a saved action. Check the summary and the locations listed under **Used in N places**. The count includes saved columns even if they are offline or outside a dock. For buttons it also includes shared controls, button groups and the floating button.

- **Add linked action** shares changes to the name, key, repeat interval and tracking wherever the action is used. Each column keeps its own order, size and compact spell label visibility.
- **Make independent copy** adds a separate action. A copied sequence keeps its recipients and steps. The original keeps its floating button and Team Bar keyboard shortcuts. Follow and Assist still use the app’s group command settings.
- **Make independent here** separates a linked action already on the dock, keeping its position and size. Choose this **before** changing a shared spell or AA because those edits save automatically.

[See the settings for a spell linked to two columns](images/dock-linked.png)

For example, link a spell to use the same tracking settings on two characters. Each column looks up the spell on its own character. If one needs a different manual shortcut, select that placement, choose **Make independent here**, then record the key. A sequence always sends to its configured recipients, even in another character’s column.

To show an effect that comes from a social or a key sequence, edit the sequence in its column, expand **Cooldown and tracked effects** and search for the effect. The timer counts that column character’s casts. For example, a slow button can track a separate bleed.

## Edit a placed action

Press **Tab** to move through the preview. A dashed outline marks keyboard focus and a chevron marks the selection. Press **Enter** or **Space** to edit. Use **Alt + arrow keys** to move an action within the current view. **Delete** on a preview action or character header removes that placement and moves focus to **Undo**. The saved action or column remains available.

**Saving…** and **Saved** appear briefly near the overlay switch. If a save fails, the error stays visible while you move around the dock. Check the message before closing Team Bar.

Click a spell, AA or button in the preview. The settings on the right follow your selection. For a group on the edge of the dock, click a button to edit the action or click the group header to edit the group.

- **When clicked** shows the detected spell gem or AA hotbutton and key when available. If another spell triggers the effect you’re watching, check the source shown here. Use **Record** or **Choose a key** to override detection. **Display only** sends no key. **Visible for target** controls when a spell appears, including **Always visible** when no target is selected.
- For a sequence, use **Recipients and keys** to choose characters or personas and press **+** for each step. A persona’s own sequence replaces the entire default. **Send only when** checks each recipient’s target before sending. **Advanced · Keyboard shortcuts** changes the shared activation and repeat keys immediately.
- Follow and Assist show the shared command settings and detected keys. Follow runs once and shows whether returning to the previous target is enabled. On **Assist me**, use **Repeat Assist for** to select who participates in repeats. Manual Assist still reaches the whole eligible group. [Run Assist alongside another repeat](first-button.md#assist-or-follow-the-active-character)
- **Display in this location** changes the size of this placement. Other copies keep their own sizes. Floating placement and automatic visibility are available in **Action Buttons**.

[View the spell inspector](images/dock-action-spell.png) · [View the sequence inspector](images/dock-action-sequence.png)

Spell and AA changes save automatically. For an attached button, choose **Save** to apply an edit or **Cancel** to discard the draft. The live pencil opens the same controls in a popover for buttons. Choose **Done** there to save.

## Preview and edit the whole dock

Select a dock in **Action Docks** to see its saved columns in order, including columns whose characters are offline. The nameplates and timers show sample values. Click a nameplate for column settings, an action to edit it, or a shared group for its controls. Click the dock name above the preview or in the left list to return to dock settings. Choose **Manage saved columns** to edit or permanently delete a saved column. Deleting a column there also removes its placement. **Dock actions → Remove dock** asks for confirmation and keeps the saved columns and buttons.

![A sample dock with three character columns, a shared group to the right, and a second group below](images/dock-preview.png)

Use **Actual size** to inspect the dock at its configured size and scroll across wide layouts. Choose **Fit to width** to see all the columns together. Zoom and preview filters leave the saved layout and the game's target alone. Selecting a preview tile never sends game input.

**NPC** and **Player** include the actions that stay visible with or without a target. Choose **Always visible** to isolate those spells, AAs and inline buttons. Spells configured for **NPC or player** still require a target and appear in the first two views only.

Click an action to edit it. Drag it to an insertion line or use Alt with the arrow keys to reorder it. Actions hidden by the filter keep their positions. Moving an action visible for both target types can change both previews. You can also drag actions in pencil mode. Choose **List**, **Compact** or **Icon** for the selected placement in the right-hand settings panel. A button without artwork or a symbol keeps its text.

![A sample spell overlay for the fictional character Alder with action groups docked beside and above its current target](images/overlay-editing.png)

The pencil lets you add shortcuts to the sides of this display. [Edit buttons on a spell overlay](button-groups.md#edit-buttons-on-a-spell-overlay)

## Check a connection or an unavailable action

Click **Reading · Sending** at the top of Team Bar to expand the character list. The counts use detected characters. Offline names remain visible in the list. **Reading** tracks fresh character and target data for Action Docks. **Sending** checks whether the input session includes that character. A window can still update health and target information while its sender is unavailable.

![Example of separate Reading and Sending results for three characters](images/dock-connections.png)

- If a character is missing, finish loading in EQ and choose **Refresh characters**. An idle reader may need a visible dock configured for that character.
- If the sender is **Retrying**, restore the EQ window and let it finish loading. Retries reconnect the sender without repeating a previous click. A blocked sender shows the next step, such as matching Windows permissions or restarting a client with an older input component.
- Expand **Technical details and logs** for the original error and links to **Team logs** and **Action Dock logs**.
- Select a spell, AA or button in the dock preview and check **In game** in the editor. It describes the current configuration and last observations. For a sequence, each recipient can have a different target. Team Bar checks them again when you press the button.
- On the live overlay, hover over an unavailable action for its reason or check the dock status when clicks pass through the window. A rejected click and a disconnected sender are separate problems.

### Try a sample condition

Choose a **Sample** condition next to the target filters. **No target** shows only persistent actions. **Offline** and **Persona hidden** let you inspect columns that would disappear in game. **On cooldown** uses a fixed example timer. **Input unavailable** shows how a cooldown can finish while a sender is disconnected. Choose **Connected** to restore the normal sample. The preview has no effect on the connection summary, current readings or saved button settings.

![Sample dock showing a cooldown in compact and list views](images/dock-sample-cooldown.png)

## Remove an action or undo a move

Choose **Remove** in the dock inspector or **Remove from this bar** in the pencil editor to remove just that placement. Other placements and the saved action remain available. **Undo** above the dock preview restores the latest removal or move in its original order. It also handles a removed column. Use it before making another layout change. Team Bar will refuse to overwrite conflicting changes.

To permanently delete a spell or AA, first remove it from every saved column. Right-click the **Action Docks** tab, choose **Action library…**, select the unused action and confirm **Delete unused action…**. Selecting a spell still in use opens its first column.

For a saved button, check its locations in **Action Buttons**. Remove all dock placements first, including those in saved columns outside a dock. Deleting the button there also removes its keyboard shortcuts, floating button and entries in button groups. Review the confirmation before continuing.

## Arrange columns

Click a nameplate for **Column settings**. Choose a character and an optional name. Under **Show for personas**, choose **Any class** or check one or more classes. Expand **Other classes** to select a class that has not been detected yet. The preview labels offline, disabled and hidden columns so you can edit them while the live dock continues to show only matching characters.

Drag a header to reorder columns. Drag either border to adjust one width. With the nameplate focused, press **Alt + Left/Right** to move or **Ctrl + Left/Right** to resize. Hold **Shift** while resizing with the keyboard for one-unit adjustments. Click **×** or **Remove from this dock** to keep the column in your library. **Undo** restores the most recent removal in its original dock.

Each saved column belongs to one dock at a time. Under **+ Add column → Existing column**, choose **Move from** to change the placement. Moving the last column out of a dock asks for confirmation. **Duplicate column** keeps the original in place. A duplicate has its own character, personas, width, order and display options. Edits to linked actions apply to both copies.

![Previewing a saved column before moving or duplicating it](images/dock-existing-column.png)

### Editing on the live overlay

Use the pencil to show the vertical **+ Add Column** strip on the right. Choose a saved column to append it. Drag a column by **Drag column** and release on a guide to change the order. Press **Esc** to cancel. The **×** removes a column from the dock and preserves its contents. Each saved column belongs to at most one dock. Choosing one already placed moves it to the new dock.

Each character column has a subtle frame and a small gap from its neighbors. To resize one column, enter pencil mode and drag its **left or right border**. The border highlights on hover and shows a horizontal resize cursor. The opposite edge stays in place. Release to save the new width or press **Esc** to cancel. Each column remembers its own width (260–700). The shared outer resize handle scales the entire dock.

The dock controls placement, scale, locking, shared controls and spacing. New columns use the dock’s nameplate defaults. Existing columns keep their own settings. To follow changes to the dock, check **Use dock nameplate settings** in the column inspector. Uncheck it to customize the two nameplates for just that column.

Each column starts with a bordered character nameplate and a separate rounded class badge, such as **Alder** with **BER**. The nameplate fills pale red for that character's HP, with a thin yellow endurance line above and a thin blue mana line below. Warrior, Monk, Rogue and Berserker hide the mana line. These are the character's own resources, even with no target selected; unavailable readings clear their fills. Hover over the name for resource percentages or over the badge for the full class name. The nameplate follows the bar's theme, and long names shorten with an ellipsis while the badge stays visible. The target nameplate below it shows the target’s name and HP percentage over a pale red health bar. Hover to see a long name in full. If HP is unavailable, the fill clears and **HP —** appears. With no target selected, the plate reads **No target**. Missing characters and inactive personas hide their columns, and remaining columns close the gap.

In **Column settings → Appearance**, turn off **Show HP, mana and endurance on nameplates** to keep just the name and class badge. Turn off **Show target nameplate** to hide the target name and HP together and move the actions up. Reading errors still appear. Both settings default to on. If you previously had separate target settings, the nameplate stays visible when either was on and stays hidden when both were off.

The wider class badge also switches to that character's game window. Click it while the bar is locked to bring a stacked EQ window to the front. This does not require a selected target, spell shortcut, or hotkey-sender connection. The character and game session are checked again before switching. The badge does not switch windows while you are editing the bar; hover over it for feedback if a window cannot be activated.

Select a spell in **Dock preview** and choose its view in the right-hand settings panel. The connected preview shows a sample green check for spells with cooldown display enabled. On the live dock, the check requires a fresh reading of zero time remaining. A missing or stale reading cannot confirm readiness. EQ still checks range, resources and the target.

- **Spell list** uses the full width of the column.
- **Compact** fits three spells per row. The alias or spell name appears beside the icon, below any timer or status. Long labels end in an ellipsis. The green ready check stays in the upper-right corner of the icon. To hide the label for just that placement, open **Action settings** and clear **Show spell name or alias** under **Display in this location**. The full name or alias is still available on hover.
- **Icon only** packs consecutive icons into as many rows as needed to fit the column. Green means active, red means missing, and gray with a countdown means missing and on cooldown. A plain frame means the effect is unconfirmed. A grouped spell turns green only when every required effect is active. With **Show if missing** off, a partially hidden group keeps a plain frame and counts the hidden parts in its summary.

Hover over a spell to see its name and shortcut. **Icon only** adds a second line with the remaining time or status, such as **Caster unknown** or **1 of 2 active**. A thicker accent frame marks a repeat. In pencil mode, clicking a watched spell opens its settings.

Saved action buttons use **Overlay display** in the main button editor. The dock inspector and pencil editor keep floating placement and auto-show options in **Action Buttons**. To place saved buttons inside a character column, choose **Inline** for the group's dock edge, or use the inline add button in pencil mode. A column’s local display choice takes priority over the button’s default view.

Use **Auto-show for character or persona** in the main saved-button editor to control visibility. No selections means always shown; multiple selections match any selected character, persona or class. A saved button retains its own recipient mappings, even when placed in another character's column. Column visibility is controlled by the bar's character and class selection.

In **Settings → General**, enable **Keep overlays on top only while EverQuest or Team Bar is active**. Other apps can cover your overlays while you work, and overlays in uncovered areas stay visible. Switching back restores their usual stacking. Timers and repeating actions continue while another app is active.

For multiple spells from one click, add a key sequence to the column and give it a keypress row for each spell. These buttons support pauses, target checks, and configurable **Repeat on long press** intervals. Short-click a saved button to run all its actions once. Long-click it to run all its actions repeatedly with a fresh random wait between cycles, until you click that button again or its target checks stop it. Any placement of the same saved button can stop the active repeat. [Add pauses and target checks](first-button.md#add-pauses-and-target-checks) · [Repeat a button until you stop it](first-button.md#repeat-a-button-until-you-stop-it)
