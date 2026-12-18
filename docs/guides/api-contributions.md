# Configure API contributions

Team Bar can send observations from supported game views to EQTradeskills or a compatible API. Each destination has its own credentials, selected data types, queue, and delivery history.

Supported game layouts are detected automatically from the running installation. After a patch, a reader whose layout cannot be verified stays disabled; hover over its tab for details. Other verified readers remain available. Merchant observations stay local and are not uploaded.

When **Enable Data Collection** is on, collection starts automatically with Team Bar and continues while Settings is hidden. Enabling it while Team Bar is running starts collection immediately; disabling it stops collection. Website sharing still uses each destination's saved opt-in and category choices.

The collector initially selects an available supported Live character. Choose the character you want in **Data Collection**. During that Team Bar session, it keeps that choice through logout and reconnects to the same character in the same game installation, including persona changes. If the character is absent or its identity is ambiguous, collection waits instead of switching to someone else. Selecting another character changes that choice. Check the character name and **Last successful read** time to confirm collection; a working hotkey connection alone does not confirm it.

1. In **Settings → Memory Reading**, select **Enable Data Collection**.
2. Open **Data Collection** and its **Share game data** settings. Select **EQTradeskills** or **Generic API**. Enter the endpoint and dedicated API key supplied by that destination.
3. Choose the categories supported by the destination. Select **Drops** to share item/NPC source associations. Turn on **Enable sharing to this destination** and select **Save**.

![Contribution settings with the EQTradeskills destination, item, spell and recipe checkboxes, endpoint, empty API key field, and sharing switch](images/api-contributions.png)

4. Open a supported view in the game. For example, opening a tradeskill window can expose recipe entries. Selecting a recipe can supply its ingredient details.
5. Open **Recently shared** to check delivery receipts. A receipt confirms that the destination received the observation. It may review the data before publishing it.

Hover over the sharing badge beside **Contributions** to see each destination’s status. Pending uploads and errors appear below the results. **Retry upload** appears when a queue can be retried.

You can turn sharing off for one destination without changing the other. Windows protects saved API keys for the current user. Keep keys out of GitHub issues, screenshots, and exported examples.

Verified inventory and inspected items can include weight, size, tribute, heroic stats, heal amount, spell damage, clairvoyance and a separate lore-equipped group. Unknown fields remain absent. Inspect the augmentation itself to collect its intrinsic focus effect; supported cast-proc references also collect the named spell definition, without treating it as an additional intrinsic item proc.

Extended item details are sent after the receiving endpoint advertises support, for both EQTradeskills and Generic API. Generic API also checks support before sending the item's effect links, such as its Focus spell. Team Bar checks again periodically after a website update; older receivers keep receiving their existing format. The Data Collection footer identifies which destination still needs support. Updating Team Bar does not change items already approved on the website: observe the item again, then review the new contribution there. Enable both Items and Spells to share effect links and their spell descriptions.

Drop collection uses Advanced Loot source entries and a verified zone even when the corpse is gone. With `/log on`, new loot messages can supply a fallback when a matching direct source was not observed. The character log is selected automatically when exactly one matches; otherwise use **Foraging / Fishing → Choose character log…**. Reading starts at the current end, so old loot messages are not imported. The receiving API must support name-only log drops; its review and publication rules still apply.

[All guides](README.md)
