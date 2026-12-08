using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace SortArmouryChest.Sorting;

/// <summary>An item stored in the glamour dresser.</summary>
public sealed class DresserEntry
{
    public required uint Index { get; init; }
    public required uint RawItemId { get; init; }
    public required uint ItemId { get; init; }
    public required bool IsHq { get; init; }
    public required string Name { get; init; }
    public required ushort Icon { get; init; }
    public required uint ArmoireId { get; init; }
    public bool Selected { get; set; } = true;
}

/// <summary>
/// The glamour dresser. Lists dresser items the armoire would take, so they can be restored
/// (free) and then stored in the armoire (also free, unlimited space). Restoring is the game's
/// own "Restore Item", one item at a time.
/// </summary>
public static unsafe class Dresser
{
    public const string AddonName = "MiragePrismPrismBox";

    public static bool IsOpen
    {
        get
        {
            var mm = MirageManager.Instance();
            return mm != null && mm->PrismBoxLoaded && Destinations.AddonVisible(AddonName);
        }
    }

    public static uint ItemAt(uint index)
    {
        var mm = MirageManager.Instance();
        if (mm == null || index >= mm->PrismBoxItemIds.Length) return 0;
        return mm->PrismBoxItemIds[(int)index];
    }

    /// <summary>
    /// Dresser items that the armoire accepts and that aren't already in it. Outfit glamours are
    /// skipped (the armoire works with single items).
    /// </summary>
    public static List<DresserEntry> ArmoireCandidates(out string? error)
    {
        error = null;
        var list = new List<DresserEntry>();
        var mm = MirageManager.Instance();
        if (mm == null || !mm->PrismBoxLoaded)
        {
            error = "Open the glamour dresser (in an inn room) to see what can move to the armoire.";
            return list;
        }

        var cabinet = &UIState.Instance()->Cabinet;
        var cabinetLoaded = cabinet->IsCabinetLoaded();

        for (var i = 0; i < mm->PrismBoxItemIds.Length; i++)
        {
            var raw = mm->PrismBoxItemIds[i];
            if (raw == 0) continue;
            var id = raw % 1_000_000;
            if (!GameData.TryGetArmoireId(id, out var cab)) continue;
            // If we know it's already in the armoire, it can stay in the dresser.
            if (cabinetLoaded && cabinet->IsItemInCabinet(cab)) continue;
            if (!GameData.TryGetItem(id, out var item)) continue;

            list.Add(new DresserEntry
            {
                Index = (uint)i,
                RawItemId = raw,
                ItemId = id,
                IsHq = raw >= 1_000_000,
                Name = item.Name.ToString(),
                Icon = item.Icon,
                ArmoireId = cab,
            });
        }
        return list;
    }
}
