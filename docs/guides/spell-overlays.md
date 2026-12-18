# Set up a spell overlay

A spell overlay shows a target’s effects, remaining time, and missing spells for a selected character or persona. These displays use optional game-data reading and require a supported game build.

1. In **Settings → Memory Reading**, select **Enable Spell Bar Data**. This lets Team Bar read target effects and timers for your overlays.
2. Open **Spell Overlays → Saved spell bars**, add a bar, and choose its character. In **Bar settings**, choose its class visibility and appearance. You can leave the name blank. Add the saved bar to a container with **+ Add spell bar**; placement belongs to the container.
3. Select **Add spells**, search the installed catalog or the current target, and choose the spells to watch. Order them within the NPC or Player section. Use **Mine**, **Others**, or **All** to choose whose effects count.
4. To make a row clickable, select its **Click Key** and any **Hold Key(s)**. Under **When clicked**, set **Repeat every** for this spell. Enter a minimum and maximum from 1 to 600 seconds. Use equal values for a fixed delay or keep the default of 1–2 seconds. Grouped effects use the parent spell’s key and delay.
5. Restore the game windows and show the overlay. A short click sends the configured shortcut once. Hold to repeat it with a fresh wait in the selected range after each key release. Click the repeating row again to stop. Repeating also stops if its target changes, disappears, or dies.

![A sample spell overlay for the fictional character Alder with action groups docked beside and above its current target](images/overlay-editing.png)

The pencil lets you add shortcuts to the sides of this display. [Edit buttons on a spell overlay](button-groups.md#edit-buttons-on-a-spell-overlay)

## Spell bar containers (release 29 testing)

Configure spells, character and persona under **Saved spell bars**. A container displays its saved sets as dedicated character columns inside **one frame**, with **one settings, pencil and padlock toolbar**. Its **Shared outside buttons** surround the whole display; inline buttons remain specific to a character column. Existing outside button groups move into their container automatically, and identical copied groups appear once.

Create a **Container**, then click **+ Add spell bar** to choose its first set. On the floating container, click the **pencil**: one thin vertical **+ Add Spell Bar** strip appears at the right edge of the character columns. Click it to open a nearby searchable picker for preconfigured sets. Selecting one appends it to the container. Click the pencil's **Done** checkmark to hide the strip and resume ordinary use. Closing the picker without choosing a bar leaves settings unchanged. Containers reference saved sets, so editing a set updates its placed display.

In pencil mode, use **Drag spell bar** to reveal temporary insertion guides before, between and after the visible columns. Drag to **Drop Spell Bar Here** and release to save the new order immediately. Press **Esc** or release outside a guide to cancel; the extra guides disappear when dragging ends. Click the bar's **×** to remove it from the container while keeping its saved spells and buttons. Removing the last bar leaves an add strip with a **✓** to finish editing. These controls do not require Settings. The settings editor also retains its ordering arrows and Remove control.

Each character column has a subtle frame, interior padding and a small gap from its neighbors. To resize just one column, enter pencil mode and drag its **left or right border**. The border highlights on hover and uses a horizontal resize cursor. Drag outward to widen or inward to narrow; the left border keeps that column's right edge in place. The width previews live and saves when you release; **Esc** cancels. Each column remembers its own width (260–700), using the same **Width** setting in its saved-bar editor. Other saved column widths and the container's shared scale remain unchanged. The shared outer resize handle still scales the entire container together.

Choosing a bar placed elsewhere moves it into this container; each saved bar has one active placement. Removing a container preserves all saved bars. Newly created bars remain in the library until you add them to a container.

The container owns placement, scale, locking and outside buttons. Its gear opens the container settings, where **Shared outside buttons** edits the same groups as the floating pencil controls. **Free placement** keeps it on the desktop; the follow option anchors it to the first available column's character. Use the shared padlock and resize handle to arrange the container together. Saved-set settings retain width, target HP visibility, character and persona. Existing separate bars and named column groups automatically become containers with their settings preserved. Hiding or removing the first column retains the shared toolbar and outside buttons on the remaining columns.

Each column starts with a bordered character nameplate and a separate rounded class badge, such as **Alder** with **BER**. The nameplate fills pale red for that character's HP, with a thin yellow endurance line above and a thin blue mana line below. Warrior, Monk, Rogue and Berserker hide the mana line. These are the character's own resources, even with no target selected; unavailable readings clear their fills. Hover over the name for resource percentages or over the badge for the full class name. The nameplate follows the bar's theme, and long names shorten with an ellipsis while the badge stays visible. Each column shows its own target and target HP below the nameplate. If target HP cannot be verified, it displays **HP unavailable**. Missing characters and inactive personas hide their columns, and remaining columns close the gap.

The wider class badge also switches to that character's game window. Click it while the bar is locked to bring a stacked EQ window to the front. This does not require a selected target, spell shortcut, or hotkey-sender connection. The character and game session are checked again before switching. The badge does not switch windows while you are editing the bar; hover over it for feedback if a window cannot be activated.

Choose **Button view** separately for each watched spell.

- **Spell list** uses the full width of the column.
- **Compact** fits three spells per row and shows the icon and timer or status.
- **Icon only** packs consecutive icons into as many rows as needed to fit the column. A green frame means the spell is active, red means it is missing, and a plain frame means its status is unconfirmed. A grouped spell turns green only when every required effect is active. With **Show if missing** off, a partially hidden group keeps a plain frame and counts the hidden parts in its summary.

Hover over a spell to see its name and shortcut. **Icon only** adds a second line with the remaining time or status, such as **Caster unknown** or **1 of 2 active**. A thicker accent frame marks a repeat. In pencil mode, clicking a watched spell opens its settings.

Saved action buttons use **Overlay display** in the main button editor. The attached-button popup focuses on name/icon, shortcuts, pauses, repeat timing and target checks; it preserves display, floating placement and visibility settings without showing those sections. To place saved buttons inside a character column, choose **Inline** for the group's dock edge, or use the inline add button in pencil mode. Buttons follow saved order, left to right and then down; full-width buttons start a new row.

Use **Auto-show for character or persona** in the main saved-button editor to control visibility. No selections means always shown; multiple selections match any selected character, persona or class. A saved button retains its own recipient mappings, even when placed in another character's column. Column visibility is controlled by the bar's character and class selection.

In **Settings → General**, enable **Keep overlays on top only while EverQuest or Team Bar is active**. Other apps can cover your overlays while you work, and overlays in uncovered areas stay visible. Switching back restores their usual stacking. Timers and repeating actions continue while another app is active.

For multiple spells from one click, add a saved button beside the overlay and give it a keypress row for each spell. These buttons support pauses, target checks, and configurable **Repeat every** intervals. Short-click a saved button to run all its actions once. Long-click it to run all its actions repeatedly with a fresh random wait between cycles, until you click that button again or its target checks stop it. Any placement of the same saved button can stop the active repeat. [Add pauses and target checks](first-button.md#add-pauses-and-target-checks) · [Repeat a button until you stop it](first-button.md#repeat-a-button-until-you-stop-it)
