# Export your Collection Depot

Team Bar can read the complete loaded Collection Depot and save its item names, IDs and quantities for the DKP website. This is a manual file export; contribution settings do not upload depot stock.

1. Enable **Data Collection** in **Settings → Memory Reading**.
2. Open the Collection Depot in EverQuest and wait for its contents to load.
3. In Team Bar, open **Data Collection → Collection Depot** and select that character.
4. Check the distinct item count and quantities, then choose **Export depot** to save a new JSON file. The DKP website assigns its configured server when importing; no server entry is needed in Team Bar.

Search only filters the displayed rows. The export always includes every item in the complete depot. Keep the game depot open and reading active until the file is saved. Export is unavailable during loading, after reading errors, when reading is paused, or when the last complete reading is stale. Unsupported client layouts disable this tab and explain why on hover.

## Compare Bazaar prices with depot stock

1. Open both **Bazaar Search** and **Collection Depot** on the same character in EverQuest. Wait for the depot to finish loading.
2. Search in EverQuest, using its collection-item filter if desired.
3. In Team Bar, select that character under **Data Collection → Bazaar**.

Each loaded listing shows its trader, **Price each** in platinum, **For sale** quantity and **In depot** quantity. Click a column heading to sort by price or depot stock. Multiple traders selling the same item retain separate listings with the same owned quantity.

**0** means the verified complete depot contains no copies. **—** means its quantity is unknown: keep the depot open and reading active, and wait for a successful refresh. Only results currently loaded in the game's Bazaar search are compared. Search and buy in EverQuest; Team Bar only reads the listings and does not upload them.

## Show only collection items you still need

1. In EverQuest, run `/outputfile achievements` on the character who will collect. It saves `Character_server-Achievements.txt` in the EverQuest folder.
2. Search the Bazaar on that character. The depot does not need to be open.
3. In **Data Collection → Bazaar**, choose **Show → Items missing from any collection**, or one expansion such as **Items missing from Favors of Fortune**.

The **Collection** column shows **Missing** with the collection's name, **Collected**, or **—** for items that are not part of a collection. Team Bar reads the selected character's export and checks it again every few seconds; run the command again after collecting items. If the same name has exports from more than one server, click **Choose export…** and pick this character's file. The filter includes the eight-piece Year of Darkpaw collections under **Events → YoDP**. If the export is missing, incomplete, unreadable or lacks the chosen expansion, only the depot stock filter applies. Team Bar retries in the background while the Bazaar tab is open and reading is enabled.

## Import on the DKP website

Open **Collection Sharing → My Contributions → Collection Depot** and select the JSON file. Choose an existing depot to update, or name a new one. Use one label per game account and server, such as **Main account**; use that same depot when exporting through another character on the account.

An import replaces only the chosen depot's stock, preserving its sharing choices and exclusions. New depots start private. Older captures cannot overwrite newer stock, and an empty complete snapshot requires explicit confirmation before clearing the stored depot. Inventory and housing sources are separate.

The file contains the observing character, UTC capture time, item IDs, names and quantities. It contains no login, password, process identifiers or installation paths. It uses format `team-bar.collection-depot`, version `1`, with a complete snapshot and an exact distinct-item count. The importer accepts files up to 8 MiB; Team Bar checks that limit before saving.
