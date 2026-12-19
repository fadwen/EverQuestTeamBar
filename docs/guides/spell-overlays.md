# Set up an action dock

An action dock holds saved character columns and shared button groups. Each column can combine spells, AAs, key sequences, Assist and Follow. Existing spell bars become character columns automatically. Team Bar saves a backup beside the overlay file before upgrading it.

1. In **Settings → Memory Reading**, turn on **Enable Spell Bar Data**. Docks and automatic detection need a supported game build.
2. Open **Action Docks** and select a saved column or choose **+ New column**. In **Bar settings**, select its character and class. Give the column a name if you like.
3. Choose **+ Add action**. Search for a saved action or create a new one. **Choose spell or AA** opens **Spells & AAs**, where you can search the installed catalog, the current target, memorized spells or alternate abilities.
4. Choose **Always visible** to keep a button on the dock even without a target. For target-based spells, select the target type, whose effects count and which triggered effects to track. In **Action settings**, use **Show cooldown when available** to control the reuse timer separately. A green checkmark means the reuse timer has expired. EQ still checks mana, range and other casting requirements.
5. Memorized spells and AAs start with automatic shortcut detection. Check the active hotbar page in EQ. Use **Record** for a manual shortcut or social, or **Choose a key** for one your keyboard lacks. **Clear** makes a button display only. A short click sends once. Hold to repeat, then click again to stop. Set **Repeat every** to a range of 1–600 seconds or use equal values for a fixed delay.
6. Choose **+ New dock**, then **+ Add column**. Give the dock a name and choose its placement. Use **Team strip & side groups** to put shared button groups above, below or beside the columns.

When a watched effect is missing and **Show cooldown when available** is enabled, a known running timer turns the button gray. List and Compact show **On cooldown** with the remaining time. Narrow Compact buttons shorten the label to **CD**. Icon view shows a gray frame and a short countdown. Hover over the icon for the full time. If the effect is still missing after the cooldown, the button turns red again. Active effects keep their duration.

Clicks and holds on a spell or AA are ignored while its cooldown is known to be running, even when you hide the timer. A repeat skips those cycles and keeps its usual interval. You can still click to stop it. **Unknown** means Team Bar cannot verify the timer, so the timer alone will not block a configured shortcut.

## Reuse an action

Right-click the **Action Docks** tab and choose **Action library** to search saved spells, AAs, sequences and group commands. Opening a placed spell takes you to its first column. To share it, select another column and use **+ Add action**. Changing a linked shortcut, alias or timer changes it everywhere. A spell uses the destination column’s character. A sequence keeps its own recipients. To give two characters independent shortcuts, create separate entries from **Spells & AAs**.

To show an effect that comes from a social or a key sequence, edit the sequence in its column, expand **Track an effect on this column’s target** and search for the effect. The timer counts that column character’s casts. For example, a slow button can track a separate bleed.

In **Dock preview**, switch **Target type** between **NPC** and **Player** to check the column layout. Always visible actions, shared spells and inline buttons appear in both views. The preview uses placeholders for timers and sends no game input.

Click an action to edit it. Drag it to an insertion line or use Alt with the arrow keys to reorder it. Actions hidden by the filter keep their positions. Moving a shared action can change both layouts. You can also drag actions in pencil mode. Choose **List**, **Compact** or **Icon** for the selected placement below the preview. A button without artwork or a symbol keeps its text. Removing an action from a column preserves the saved action.

![A sample spell overlay for the fictional character Alder with action groups docked beside and above its current target](images/overlay-editing.png)

The pencil lets you add shortcuts to the sides of this display. [Edit buttons on a spell overlay](button-groups.md#edit-buttons-on-a-spell-overlay)

## Arrange columns

Use the pencil to show the vertical **+ Add Column** strip on the right. Choose a saved column to append it. Drag a column by **Drag column** and release on a guide to change the order. Press **Esc** to cancel. The **×** removes a column from the dock and preserves its contents. Each saved column belongs to at most one dock. Choosing one already placed moves it to the new dock.

Each character column has a subtle frame and a small gap from its neighbors. To resize one column, enter pencil mode and drag its **left or right border**. The border highlights on hover and shows a horizontal resize cursor. The opposite edge stays in place. Release to save the new width or press **Esc** to cancel. Each column remembers its own width (260–700). The shared outer resize handle scales the entire dock.

The dock controls placement, scale, locking, shared button groups and spacing. Use its gear to change these settings. You can switch character resource bars and target nameplates on or off across the dock. You can also change them for individual columns.

Each column starts with a bordered character nameplate and a separate rounded class badge, such as **Alder** with **BER**. The nameplate fills pale red for that character's HP, with a thin yellow endurance line above and a thin blue mana line below. Warrior, Monk, Rogue and Berserker hide the mana line. These are the character's own resources, even with no target selected; unavailable readings clear their fills. Hover over the name for resource percentages or over the badge for the full class name. The nameplate follows the bar's theme, and long names shorten with an ellipsis while the badge stays visible. The target nameplate below it shows the target’s name and HP percentage over a pale red health bar. Hover to see a long name in full. If HP is unavailable, the fill clears and **HP —** appears. With no target selected, the plate reads **No target**. Missing characters and inactive personas hide their columns, and remaining columns close the gap.

In **Bar appearance**, turn off **Show HP, mana and endurance on nameplates** to keep just the name and class badge. Turn off **Show target nameplate** to hide the target name and HP together and move the actions up. Reading errors still appear. Both settings default to on. If you previously had separate target settings, the nameplate stays visible when either was on and stays hidden when both were off.

The wider class badge also switches to that character's game window. Click it while the bar is locked to bring a stacked EQ window to the front. This does not require a selected target, spell shortcut, or hotkey-sender connection. The character and game session are checked again before switching. The badge does not switch windows while you are editing the bar; hover over it for feedback if a window cannot be activated.

Select a spell in **Dock preview** and choose its view below the preview. The preview shows a sample green check for each action with cooldown display enabled. On the live dock, the check appears only when the reuse timer has expired.

- **Spell list** uses the full width of the column.
- **Compact** fits three spells per row. The alias or spell name appears beside the icon, below any timer or status. Long labels end in an ellipsis. The green ready check stays in the upper-right corner of the icon. To hide the label for just that placement, open **Action settings** and clear **Show spell name or alias** below **Spell alias**. The full name or alias is still available on hover.
- **Icon only** packs consecutive icons into as many rows as needed to fit the column. Green means active, red means missing, and gray with a countdown means missing and on cooldown. A plain frame means the effect is unconfirmed. A grouped spell turns green only when every required effect is active. With **Show if missing** off, a partially hidden group keeps a plain frame and counts the hidden parts in its summary.

Hover over a spell to see its name and shortcut. **Icon only** adds a second line with the remaining time or status, such as **Caster unknown** or **1 of 2 active**. A thicker accent frame marks a repeat. In pencil mode, clicking a watched spell opens its settings.

Saved action buttons use **Overlay display** in the main button editor. The attached-button popup focuses on name/icon, shortcuts, pauses, repeat timing and target checks; it preserves display, floating placement and visibility settings without showing those sections. To place saved buttons inside a character column, choose **Inline** for the group's dock edge, or use the inline add button in pencil mode. A column’s local display choice takes priority over the button’s default view.

Use **Auto-show for character or persona** in the main saved-button editor to control visibility. No selections means always shown; multiple selections match any selected character, persona or class. A saved button retains its own recipient mappings, even when placed in another character's column. Column visibility is controlled by the bar's character and class selection.

In **Settings → General**, enable **Keep overlays on top only while EverQuest or Team Bar is active**. Other apps can cover your overlays while you work, and overlays in uncovered areas stay visible. Switching back restores their usual stacking. Timers and repeating actions continue while another app is active.

For multiple spells from one click, add a key sequence to the column and give it a keypress row for each spell. These buttons support pauses, target checks, and configurable **Repeat every** intervals. Short-click a saved button to run all its actions once. Long-click it to run all its actions repeatedly with a fresh random wait between cycles, until you click that button again or its target checks stop it. Any placement of the same saved button can stop the active repeat. [Add pauses and target checks](first-button.md#add-pauses-and-target-checks) · [Repeat a button until you stop it](first-button.md#repeat-a-button-until-you-stop-it)
