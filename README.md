<img align="left" src="images/icon.png" width="80" height="80" alt="Sort Armoury Chest icon"/>

# Sort Armoury Chest

Clear out gear you've outgrown, without touching your gearsets.
<br clear="left"/>

A Dalamud plugin for the gear that piles up in your Armoury Chest as you level classes. It works out what you no longer need and moves it to your **inventory**, the **armoire**, a **retainer's inventory** or your **chocobo saddlebag**. Nothing saved in a gearset is touched, and neither is anything that would be an upgrade for a class you've levelled.

It can also find items in your **glamour dresser** that the armoire would take, and take them out so they can go to the armoire instead.

## Install

This plugin isn't on the official Dalamud plugin list. It's available from [benwhale's plugin repository](https://github.com/benwhale/dalamud-plugins): add that to Dalamud once, and after that this plugin installs and updates like any other.

You need [XIVLauncher](https://goatcorp.github.io/) with Dalamud (in-game plugins) enabled.

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Scroll past **Dev Plugin Locations** to **Custom Plugin Repositories**. If there's a warning, read it and accept it.
3. Paste this URL into the empty box, click **+**, and make sure **Enabled** is ticked:
   ```
   https://raw.githubusercontent.com/benwhale/dalamud-plugins/main/repo.json
   ```
4. Click **Save and Close**.
5. Type `/xlplugins`, search for **Sort Armoury Chest** and click **Install**.

Adding the repository doesn't install anything by itself; it just makes the plugins available.

## Using it

Type `/sortarmoury`. The **Armoury Chest** tab lists everything it thinks you don't need, each with the reason it's not needed. A collapsed **Keeping** section lists everything else, also with reasons.

### Pull it all out and decide

To clear the Armoury Chest first and choose what happens to each item afterwards:

1. With no other window open, **Move to:** is set to **Inventory**. This works anywhere, except in combat, while crafting, while trading or while changing areas.
2. Untick anything you want to leave where it is, then click **Move N to Inventory**.
3. Turn the items in to your Grand Company, put them in the glamour dresser or armoire, sell them, or whatever you like.

If there's more than your bags can hold, it moves as many as fit. Clear those out, then click it again for the rest. Anything you untick stays unticked (every copy of it) until you reload the plugin.

### Put what's left in order

Click **Sort Armoury Chest** to put every tab in order, highest item level first. Tick **Sort after moving items** to have that happen each time a move finishes (off by default). It replaces any order you've arranged by hand, and it won't run in combat, while crafting or trading, or while changing areas.

### Send it straight somewhere

1. Open the place you want them to go: the armoire, a retainer's inventory (summoning bell → "Entrust or withdraw items"), or your chocobo saddlebag.
2. The window notices and shows **Move to:** with whatever is open. If more than one is open, pick one.
3. Untick anything you want to keep, then click **Move N to …**.

Right-click any item and choose **Always keep this item** to keep it out of the list for good.

`/sortarmoury config` opens the settings.

### Glamour dresser → armoire

The armoire is free and has no size limit. The glamour dresser holds 800 items and costs a prism for each one stored. So anything the armoire accepts is better off in the armoire.

1. At the glamour dresser in an inn room, open the **Glamour dresser → armoire** tab. It lists dresser items the armoire accepts that aren't already in it.
2. Click **Take N out of the dresser**. This is the game's own **Restore Item**, and it's free. You need free inventory or Armoury Chest space.
3. Open the armoire and use the **Armoury Chest** tab to store them.

Dyes aren't kept in the armoire.

## What counts as "not needed"

An item is **kept** if any of these is true:

- **It's in a gearset.** The plugin holds back as many copies as a single gearset uses, so 2 for a doubled ring. A copy you're wearing counts first, so a spare in the Armoury Chest isn't held back for nothing.
- **It's an upgrade for a class you've levelled.** For each class or job you've levelled, the plugin finds the best piece you own in each slot that it can wear at its current level. If that beats what the class's gearset has in that slot, it's kept. For example, if your Reaper is Lv74 but its gearset still has Lv70 gear, the Lv74 pieces in your Armoury Chest stay. For classes without a gearset, the best piece you own for each slot is kept.
- **It's on your always-keep list.**
- **It's a Cosmic Exploration relic tool you haven't finished.** These are kept however low their item level is, and the **Keeping** list shows which stage each one in your Armoury Chest is at, and whether it or another tool you're wearing or carrying has the higher item level. Finished tools follow the same rules as everything else.
- **Optional:** it's gear a class will be able to wear within a few levels. Set **Also keep gear up to this many levels ahead** in the settings (off by default).

Everything else counts as not needed. Classes and their jobs (GLA/PLD, ARC/BRD and so on) share a level, so they're treated as one.

## Where things can go

| | Inventory | Armoire | Retainer / saddlebag |
|---|---|---|---|
| What fits | Anything | Only items the armoire accepts (mostly event, store and seasonal gear) | Anything |
| Space | 140 slots | Unlimited | Retainer 175 slots, saddlebag 70 (140 with the Companion premium) |
| Cost | Free | Free | Free |

- **Armoire first:** with the default settings, anything the armoire accepts only ever goes to the armoire, never to a retainer or the saddlebag. (Your inventory takes everything, and marks what the armoire would accept.) Those items show "Goes to the armoire" when a retainer or the saddlebag is open.
- **Unique items:** a retainer or the saddlebag that already has a copy of a unique item won't get another.
- **Armoire safety:** the game picks which copy it stores in the armoire. So if you own two copies of an item and one is in a gearset, the plugin won't send that item to the armoire, to avoid the game taking the gearset's copy.

### Why not the glamour dresser?

Storing in the dresser costs a glamour prism per item and permanently strips materia, aetherial bonuses and spiritbond. That's a better decision to make one item at a time in the game's own window.

## How it moves things

- **Inventory, retainer and saddlebag:** one `InventoryManager.MoveItemSlot` per item into a free slot. That's the same as dragging it yourself, and the same approach as Artisan and AutoRetainer.
- **Armoire:** the game's own store function (`Cabinet.StoreCabinetItem`).
- **Sorting:** the game's own `/itemsort` command, which also replaces any `/itemsort` conditions you've set for the Armoury Chest.
- **Dresser:** the game's own restore function (`MirageManager.RestorePrismBoxItem`).

Each move waits until the game confirms it, then pauses before the next (around 300 ms by default, adjustable in settings). Pauses vary each time, with the occasional longer break, so a long run never has a machine-perfect rhythm. If an item won't move after two tries, it's skipped and listed (hover over "skipped" in the window) rather than stopping the whole run. Moving stops if you close the destination window, or, when moving to your inventory, if you enter combat, start crafting or trading, or change areas. The plugin only moves an item from the exact slot it saw it in, and never goes looking for another copy that might belong to a gearset.

## Status

Early version: it hasn't had much in-game use yet. For a first run, move a couple of obviously useless items and check the result before doing a big clear-out.

## Support

This is a personal project shared with friends, as is. It isn't actively maintained, so issues and requests may go unanswered, and after a big game patch it may stop working until it's updated. If you do report a problem, include what you were doing and the plugin's lines from `/xllog` (type `SortArmouryChest` in its filter box).

## Disclaimer

Using any third-party plugin, including this one, is against the FINAL FANTASY XIV Terms of Service, and Square Enix has said that accounts using them can be suspended or banned. **You use this plugin at your own risk.**

This plugin doesn't only change what you see. When you ask it to, it acts for you: it moves items from your Armoury Chest to your inventory, the armoire, a retainer or your chocobo saddlebag, and takes items out of your glamour dresser. Those are the same moves you could make by hand, made at a person's pace, and it never acts on its own. But they are real actions sent to the game's servers.

To keep your risk low, don't show the plugin on stream or in screenshots, and don't talk about it in game or in public channels.

This plugin is provided "as is", without warranty of any kind. The author isn't responsible for anything that happens to your account, items or game as a result of using it.

## Legal

FINAL FANTASY is a registered trademark of Square Enix Holdings Co., Ltd. FINAL FANTASY XIV © SQUARE ENIX CO., LTD. All Rights Reserved. This project is not affiliated with or endorsed by Square Enix.

## For developers

### Building it yourself

Requires the .NET 10 SDK and Dalamud API 15.

```
cd SortArmouryChest
dotnet build -c Release
```

Then in game, open `/xlsettings` → **Experimental** → **Dev Plugin Locations**, add the full path to `SortArmouryChest\bin\Release\SortArmouryChest.dll`, and enable the plugin under `/xlplugins` → **Dev Tools**.

### Releasing a new version

Any of these builds the plugin, publishes a release with `latest.zip`, and the plugin repository picks it up within about 30 minutes:

- **Bump the version:** merge a change to `main` that raises `<Version>` in the `.csproj`. If that version hasn't been released yet, the **Release** Action releases it.
- **Run it by hand:** Actions → **Release** → **Run workflow**. Leave the version blank to release the `.csproj`'s version, or type one like `1.2.3`.
- **The classic way:** Releases → **Draft a new release**, type a new tag like `v1.2.3`, **Generate release notes**, then **Publish release**.

### Automatic rebuilds

The **Auto-rebuild** Action checks hourly (on a cheap Linux machine, starting the Windows build only when needed) whether stable Dalamud has moved to a new API version (that happens with big game patches). If it has, it switches the plugin to the matching SDK, builds it and, if it builds cleanly, publishes a new release on its own. If the build fails, nothing is published and it opens an issue with the errors (GitHub emails you about new issues). To test it without a real update, run it from the Actions tab with **pretend_built_for_api** set to an older version and **dry_run** ticked.
