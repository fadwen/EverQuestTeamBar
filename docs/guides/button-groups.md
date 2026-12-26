# Arrange buttons and groups

A group holds references to your saved buttons. Adding a saved button to another group reuses its shortcuts, pauses, repeat interval, and target checks.

## Build a floating group

1. In **Action Buttons**, switch to **Groups** and choose **+ Add group**. Use the pencil to rename the group, or leave its title blank.
2. Select **+ Button** in a column. Search for a saved button and check its recipients and shortcut. Use **+ Column** to add another column.
3. Drag a button’s dotted grip to reorder it or move it between columns. You can also select a row and use **Alt** with an arrow key.
4. Right-click a button or group in the list and choose **Floating placement** to choose free placement or follow a character’s game window. Set size, opacity, and movement locking in **Settings → Floating controls**.

![Position settings with the floating control set to follow Rowan’s window and separate saved monitor positions](images/window-placement.png)

## Edit buttons on a spell overlay

1. Select the **pencil** on a spell overlay. Click a group’s title to rename it, or clear the field to hide the title during play. Press **Enter** to save or **Esc** to cancel.
2. Use **+** on an empty edge to place its first button. Inside a group, click **+** in the row and column you want. For example, click the **+** to the right of the third button to start a new column on row three. The two spaces above it stay empty until you fill them. The **+** below each column adds a button on the next row of the group.
3. Check the destination in **Add an action**. Pick **Follow me**, **Assist me** or **Invite me** directly, or choose **Create New → Key sequence**. A character column also offers **Spell, AA or item** and **Display-only tracking**. For a saved button, choose **Use Existing**, search and click the button to open its configuration. Choose **Add linked action** to share edits or **Make independent copy** for separate settings. [How links and copies work](spell-overlays.md#reuse-an-action)
4. Click a placed button to edit it. Under **When clicked**, set **Any class** for a character default or expand the character to choose personas. Click **+** to record a key or [target a group member](first-button.md#target-a-group-member-by-name). Muted keys show the inherited sequence until you record a persona override. Uncheck that persona to restore the default. Click a key to change it or set **Pause after** in seconds. Drag steps within a row to reorder them. Use **Send only when** and **Stop when target changes or dies** to configure target checks. [How pauses and target checks work](first-button.md#add-pauses-and-target-checks). To enable repeating, check **Allow repeat on long press** and set the interval under **Repeat every**. Click once to run the sequence, hold to repeat it, and click any placement of that saved button to stop. [How repeat works](first-button.md#repeat-a-button-until-you-stop-it). Click the icon beside the name to search the built-in item and spell artwork by icon ID or spell name. No EQ folder is required. **Game artwork…** optionally uses an installation's newer artwork and spell names; built-in icons remain available. Builds that include item names also let you search by item name. Clear the name for a centered icon.
5. Edits to existing buttons save automatically. Select **Done** to close the editor or **Add to bar** to place a new button. Use the bar’s checkmark to finish editing. If you want a separate copy of a linked button, choose **Make independent here** before editing it.

**Remove from this bar** keeps the saved button. Removing the last button in a group column collapses that column. If the whole group is empty, use the **+** on that edge to add its first button again. To reverse the last removal or move, open **Action Docks** and choose [Undo](spell-overlays.md#remove-an-action-or-undo-a-move) above the preview.

Click another button or use the **arrow keys** to move between hotkeys, spells, AAs and items on the same dock. The editor stays in place while the gold outline, pencil and line move to the selected button. Drag the heading to reposition the editor. If you are typing, press **Tab** to move to a button or checkbox before using the arrows.

![A sample spell overlay in edit mode showing buttons, row and column controls, and an empty edge ready for a new button](images/overlay-editing.png)

While the pencil is on, drag a button to rearrange it. The button menu closes and a preview follows your pointer. Drop into an empty dotted cell to line the button up with that row, or onto a thin dotted strip to insert it before another button. Each row also has a dotted space on the right for starting a new column there. The space under your pointer highlights before you release. Press **Esc** to cancel.

![The Cure button being dragged to the highlighted dotted space between two buttons in the Combat group](images/overlay-dragging.png)

[All guides](README.md)
