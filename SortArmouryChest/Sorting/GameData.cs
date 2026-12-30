using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace SortArmouryChest.Sorting;

/// <summary>Equipment slot indices, the same layout the game uses for equipped items and gearsets.</summary>
public static class Slot
{
    public const int MainHand = 0, OffHand = 1, Head = 2, Body = 3, Hands = 4, Waist = 5, Legs = 6, Feet = 7,
        Ears = 8, Neck = 9, Wrists = 10, RingRight = 11, RingLeft = 12, SoulCrystal = 13;

    public static readonly int[] Sortable = [MainHand, OffHand, Head, Body, Hands, Legs, Feet, Ears, Neck, Wrists, RingRight];

    public static string Name(int slot) => slot switch
    {
        MainHand => "Main Hand",
        OffHand => "Off Hand",
        Head => "Head",
        Body => "Body",
        Hands => "Hands",
        Legs => "Legs",
        Feet => "Feet",
        Ears => "Earrings",
        Neck => "Necklace",
        Wrists => "Bracelets",
        RingRight or RingLeft => "Rings",
        _ => $"Slot {slot}",
    };
}

/// <summary>Cached lookups into the game's Excel sheets.</summary>
public static class GameData
{
    public static readonly InventoryType[] ArmouryContainers =
    [
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody,
        InventoryType.ArmoryHands, InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar,
        InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
    ];

    public static readonly InventoryType[] Bags =
        [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    private static Dictionary<uint, uint>? armoireByItem;
    private static readonly Dictionary<uint, PropertyInfo?> ClassJobColumns = new();

    /// <summary>Item id → Cabinet (armoire) row id, for items the armoire accepts.</summary>
    public static IReadOnlyDictionary<uint, uint> ArmoireByItem =>
        armoireByItem ??= Plugin.DataManager.GetExcelSheet<Cabinet>()
            .Where(c => c.Item.RowId != 0)
            .GroupBy(c => c.Item.RowId)
            .ToDictionary(g => g.Key, g => g.First().RowId);

    public static bool TryGetArmoireId(uint itemId, out uint cabinetId) => ArmoireByItem.TryGetValue(itemId, out cabinetId);

    private static Dictionary<uint, (int Stage, int Stages)>? cosmicTools;

    /// <summary>
    /// Cosmic Exploration relic tools: item id → which stage it is (from 1) and how many stages there are.
    /// Read from the game's own table, so stages added in later patches are picked up.
    /// </summary>
    private static Dictionary<uint, (int Stage, int Stages)> CosmicTools
    {
        get
        {
            if (cosmicTools != null) return cosmicTools;
            var tools = new Dictionary<uint, (int, int)>();
            try
            {
                foreach (var row in Plugin.DataManager.GetExcelSheet<WKSCosmoToolClass>())
                {
                    var stages = row.Stages.Select(s => s.Item.RowId).Where(id => id != 0).ToList();
                    for (var i = 0; i < stages.Count; i++)
                        tools.TryAdd(stages[i], (i + 1, stages.Count));
                }
            }
            catch (System.Exception e)
            {
                // Don't let a changed table break the whole scan.
                Plugin.Log.Error(e, "Couldn't read the Cosmic Exploration tool list");
            }
            return cosmicTools = tools;
        }
    }

    public static bool TryGetCosmicStage(uint itemId, out int stage, out int stages)
    {
        var found = CosmicTools.TryGetValue(itemId, out var t);
        (stage, stages) = t;
        return found;
    }

    public static bool TryGetItem(uint itemId, out Item item) =>
        Plugin.DataManager.GetExcelSheet<Item>().TryGetRow(itemId, out item);

    /// <summary>The slot an item goes in (rings report <see cref="Slot.RingRight"/>), or -1 if it isn't sortable gear.</summary>
    public static int PrimarySlot(in Item item)
    {
        if (!item.EquipSlotCategory.IsValid) return -1;
        var e = item.EquipSlotCategory.Value;
        if (e.MainHand > 0) return Slot.MainHand;
        if (e.OffHand > 0) return Slot.OffHand;
        if (e.Head > 0) return Slot.Head;
        if (e.Body > 0) return Slot.Body;
        if (e.Gloves > 0) return Slot.Hands;
        if (e.Legs > 0) return Slot.Legs;
        if (e.Feet > 0) return Slot.Feet;
        if (e.Ears > 0) return Slot.Ears;
        if (e.Neck > 0) return Slot.Neck;
        if (e.Wrists > 0) return Slot.Wrists;
        if (e.FingerR > 0 || e.FingerL > 0) return Slot.RingRight;
        return -1;
    }

    /// <summary>ClassJobCategory has one bool column per ClassJob, named by its English abbreviation.</summary>
    private static readonly Dictionary<(uint, uint), bool> CategoryCache = new();

    public static bool CategoryIncludes(uint categoryId, uint classJob)
    {
        if (CategoryCache.TryGetValue((categoryId, classJob), out var cached)) return cached;
        var result = CategoryIncludesUncached(categoryId, classJob);
        CategoryCache[(categoryId, classJob)] = result;
        return result;
    }

    private static bool CategoryIncludesUncached(uint categoryId, uint classJob)
    {
        if (!ClassJobColumns.TryGetValue(classJob, out var prop))
        {
            var abbr = Plugin.DataManager.GetExcelSheet<ClassJob>(ClientLanguage.English)
                .TryGetRow(classJob, out var cj) ? cj.Abbreviation.ToString() : "";
            prop = string.IsNullOrEmpty(abbr) ? null : typeof(ClassJobCategory).GetProperty(abbr);
            ClassJobColumns[classJob] = prop;
        }
        if (prop == null) return false;
        if (!Plugin.DataManager.GetExcelSheet<ClassJobCategory>().TryGetRow(categoryId, out var cat)) return false;
        return (bool)prop.GetValue(cat)!;
    }

    public static string ClassJobAbbreviation(uint classJob) =>
        Plugin.DataManager.GetExcelSheet<ClassJob>().TryGetRow(classJob, out var cj) ? cj.Abbreviation.ToString() : $"#{classJob}";
}
