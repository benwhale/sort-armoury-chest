# Sort Armoury Chest

A Dalamud plugin for the gear that piles up in your Armoury Chest as you level classes. It works out what you no longer need and moves it to the **armoire**, a **retainer's inventory** or your **chocobo saddlebag**. Nothing saved in a gearset is touched, and neither is anything that would be an upgrade for a class you've levelled.

It can also find items in your **glamour dresser** that the armoire would take, and take them out so they can go to the armoire instead.

## Install

Add the plugin repository once, then install from the plugin list (you get updates automatically):

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste
   `https://raw.githubusercontent.com/benwhale/dalamud-plugins/main/repo.json`,
   tick **Enabled**, click **+**, then **Save and Close**.
3. Type `/xlplugins`, search for **Sort Armoury Chest** and click **Install**.

## Using it

Type `/sortarmoury`. The **Armoury Chest** tab lists everything it thinks you don't need, each with the reason it's not needed. A collapsed **Keeping** section lists everything else, also with reasons.

To move items:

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
- **Optional:** it's gear a class will be able to wear within a few levels. Set **Also keep gear up to this many levels ahead** in the settings (off by default).

Everything else counts as not needed. Classes and their jobs (GLA/PLD, ARC/BRD and so on) share a level, so they're treated as one.

## Where things can go

| | Armoire | Retainer / saddlebag |
|---|---|---|
| What fits | Only items the armoire accepts (mostly event, store and seasonal gear) | Anything |
| Space | Unlimited | Retainer 175 slots, saddlebag 70 (140 with the Companion premium) |
| Cost | Free | Free |

- **Armoire first:** with the default settings, anything the armoire accepts only ever goes to the armoire, never to a retainer or the saddlebag. Those items show "Goes to the armoire" when a retainer or the saddlebag is open.
- **Unique items:** a retainer or the saddlebag that already has a copy of a unique item won't get another.
- **Armoire safety:** the game picks which copy it stores in the armoire. So if you own two copies of an item and one is in a gearset, the plugin won't send that item to the armoire, to avoid the game taking the gearset's copy.

### Why not the glamour dresser?

Storing in the dresser costs a glamour prism per item and permanently strips materia, aetherial bonuses and spiritbond. That's a better decision to make one item at a time in the game's own window.

## How it moves things

- **Retainer and saddlebag:** one `InventoryManager.MoveItemSlot` per item into a free slot. That's the same as dragging it yourself, and the same approach as Artisan and AutoRetainer.
- **Armoire:** the game's own store function (`Cabinet.StoreCabinetItem`).
- **Dresser:** the game's own restore function (`MirageManager.RestorePrismBoxItem`).

Each move waits until the game confirms it before starting the next. If an item won't move after two tries, it's skipped and listed (hover over "skipped" in the window) rather than stopping the whole run. Moving stops if you close the destination window. The plugin only moves an item from the exact slot it saw it in, and never goes looking for another copy that might belong to a gearset.

## Building it yourself

Requires the .NET 10 SDK and Dalamud API 15.

```
cd SortArmouryChest
dotnet build -c Release
```

Then in game, open `/xlsettings` → **Experimental** → **Dev Plugin Locations**, add the full path to `SortArmouryChest\bin\Release\SortArmouryChest.dll`, and enable the plugin under `/xlplugins` → **Dev Tools**.

## Not tested in game yet

It compiles against Dalamud 15.0.4.2, but nothing has been tried in game yet. For a first run, try moving a couple of obviously useless items to a retainer, and check `/xllog` if anything looks off.

## Releasing a new version

On GitHub, go to **Releases → Draft a new release**, type a new tag like `v1.2.3` (choose "Create new tag on publish"), click **Generate release notes**, then **Publish release**. (Or from a terminal: `gh release create v1.2.3 --generate-notes`.) The **Release** Action builds the plugin with that version and attaches `latest.zip` to the release, and the plugin repository picks it up within about 30 minutes.

## Disclaimer

Third-party tools are against the FFXIV Terms of Service. Use at your own risk.
