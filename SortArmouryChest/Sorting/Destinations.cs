using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace SortArmouryChest.Sorting;

public enum DestinationKind
{
    Armoire,
    Retainer,
    Saddlebag,
    Inventory,
}

/// <summary>
/// The places junk can go. The armoire, a retainer's inventory and the chocobo saddlebag only work
/// while their game window is open, the same as moving items by hand. Your own inventory bags are
/// always available, so you can pull everything out and decide what to do with it afterwards.
/// </summary>
public static unsafe class Destinations
{
    private static readonly InventoryType[] RetainerPages =
    [
        InventoryType.RetainerPage1, InventoryType.RetainerPage2, InventoryType.RetainerPage3, InventoryType.RetainerPage4,
        InventoryType.RetainerPage5, InventoryType.RetainerPage6, InventoryType.RetainerPage7,
    ];

    private static readonly InventoryType[] SaddlebagPages =
        [InventoryType.SaddleBag1, InventoryType.SaddleBag2, InventoryType.PremiumSaddleBag1, InventoryType.PremiumSaddleBag2];

    public static string Name(DestinationKind kind) => kind switch
    {
        DestinationKind.Armoire => "Armoire",
        DestinationKind.Retainer => RetainerName() is { Length: > 0 } n ? $"Retainer ({n})" : "Retainer",
        DestinationKind.Saddlebag => "Chocobo saddlebag",
        DestinationKind.Inventory => "Inventory",
        _ => kind.ToString(),
    };

    public static bool AddonVisible(string name)
    {
        var a = Plugin.GameGui.GetAddonByName(name);
        return !a.IsNull && a.IsVisible;
    }

    public static bool IsOpen(DestinationKind kind) => kind switch
    {
        DestinationKind.Armoire => AddonVisible("Cabinet") && UIState.Instance()->Cabinet.IsCabinetLoaded(),
        DestinationKind.Retainer => ActiveRetainerId() != 0 && (AddonVisible("InventoryRetainer") || AddonVisible("InventoryRetainerLarge")),
        DestinationKind.Saddlebag => AddonVisible("InventoryBuddy"),
        DestinationKind.Inventory => true,
        _ => false,
    };

    /// <summary>Everywhere items can go right now. Inventory is last, so an open window is preferred.</summary>
    public static IEnumerable<DestinationKind> Open() =>
        new[] { DestinationKind.Armoire, DestinationKind.Retainer, DestinationKind.Saddlebag, DestinationKind.Inventory }.Where(IsOpen);

    /// <summary>
    /// The other destinations need a window you can't have open in these situations. Inventory
    /// doesn't, so check for them here. Returns null if it's fine to move items.
    /// </summary>
    public static string? InventoryBlockedBy()
    {
        var c = Plugin.Condition;
        if (c[ConditionFlag.InCombat]) return "you're in combat";
        if (c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51]) return "you're changing areas";
        if (c[ConditionFlag.Crafting]) return "you're crafting";
        if (c[ConditionFlag.TradeOpen]) return "you're trading";
        return null;
    }

    public static ulong ActiveRetainerId()
    {
        var rm = RetainerManager.Instance();
        if (rm == null || !rm->IsReady) return 0;
        var r = rm->GetActiveRetainer();
        return r == null ? 0 : r->RetainerId;
    }

    private static string RetainerName()
    {
        var rm = RetainerManager.Instance();
        if (rm == null || !rm->IsReady) return "";
        var r = rm->GetActiveRetainer();
        return r == null ? "" : r->NameString;
    }

    public static InventoryType[] Containers(DestinationKind kind) => kind switch
    {
        DestinationKind.Retainer => RetainerPages,
        DestinationKind.Saddlebag => SaddlebagPages,
        DestinationKind.Inventory => GameData.Bags,
        _ => [],
    };

    /// <summary>Free slots in a retainer, the saddlebag or your bags (the armoire has no limit).</summary>
    public static int FreeSlots(DestinationKind kind)
    {
        if (kind == DestinationKind.Armoire) return int.MaxValue;
        var im = InventoryManager.Instance();
        var free = 0;
        foreach (var t in Containers(kind))
        {
            var c = im->GetInventoryContainer(t);
            if (c == null || !c->IsLoaded) continue;
            for (var i = 0; i < c->Size; i++)
            {
                var it = c->GetInventorySlot(i);
                if (it != null && it->ItemId == 0) free++;
            }
        }
        return free;
    }

    public static bool TryFindFreeSlot(DestinationKind kind, out InventoryType type, out ushort slot)
    {
        var im = InventoryManager.Instance();
        foreach (var t in Containers(kind))
        {
            var c = im->GetInventoryContainer(t);
            if (c == null || !c->IsLoaded) continue;
            for (var i = 0; i < c->Size; i++)
            {
                var it = c->GetInventorySlot(i);
                if (it != null && it->ItemId == 0)
                {
                    type = t;
                    slot = (ushort)i;
                    return true;
                }
            }
        }
        type = default;
        slot = 0;
        return false;
    }

    public static bool Contains(DestinationKind kind, uint itemId)
    {
        var im = InventoryManager.Instance();
        foreach (var t in Containers(kind))
        {
            var c = im->GetInventoryContainer(t);
            if (c == null || !c->IsLoaded) continue;
            for (var i = 0; i < c->Size; i++)
            {
                var it = c->GetInventorySlot(i);
                if (it != null && it->ItemId == itemId) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Can this item go to this destination? Returns null if yes, or a short reason if not.
    /// </summary>
    public static string? CannotAccept(DestinationKind kind, GearPiece p, bool armoireOnlyForArmoireItems)
    {
        switch (kind)
        {
            case DestinationKind.Armoire:
                if (p.ArmoireId is not { } cab) return "The armoire doesn't take this";
                if (UIState.Instance()->Cabinet.IsItemInCabinet(cab)) return "Already in your armoire";
                // The game picks which copy to store, so don't risk it taking the gearset's copy.
                if (p.HasGearsetCopy) return "Another copy is in a gearset";
                return null;

            case DestinationKind.Inventory:
                return GameData.Bags.Contains(p.Container) ? "Already in your inventory" : null;

            default:
                if (armoireOnlyForArmoireItems && p.ArmoireId != null) return "Goes to the armoire";
                // Game rule: you can't hold two copies of a unique item in one place.
                if (p.IsUnique && Contains(kind, p.ItemId)) return "Already has a copy (unique)";
                return null;
        }
    }
}
