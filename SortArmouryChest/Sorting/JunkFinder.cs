using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;

namespace SortArmouryChest.Sorting;

/// <summary>One physical piece of gear in your Armoury Chest (or bags).</summary>
public sealed class GearPiece
{
    public required uint ItemId { get; init; }
    public required bool IsHq { get; init; }
    public required string Name { get; init; }
    public required ushort Icon { get; init; }
    public required uint ItemLevel { get; init; }
    public required byte LevelEquip { get; init; }
    public required bool IsUnique { get; init; }
    public required int MateriaCount { get; init; }
    public required uint ClassJobCategory { get; init; }
    public required int Slot { get; init; }
    public required InventoryType Container { get; init; }
    public required ushort ContainerSlot { get; init; }

    /// <summary>Another copy of this item is saved in a gearset.</summary>
    public bool HasGearsetCopy { get; set; }

    /// <summary>Cabinet row id if the armoire accepts this item, else null.</summary>
    public uint? ArmoireId { get; init; }

    public string DisplayName => IsHq ? $"{Name} " : Name;
}

public enum Verdict
{
    Junk,
    InGearset,
    Upgrade,
    Upcoming,
    AlwaysKeep,
    CosmicTool,
}

public sealed class SortedItem
{
    public required GearPiece Piece { get; init; }
    public required Verdict Verdict { get; set; }
    public required string Reason { get; set; }
}

public sealed class SortResult
{
    public List<SortedItem> Junk { get; } = new();
    public List<SortedItem> Kept { get; } = new();
    public string? Error { get; init; }

    public static SortResult Fail(string error) => new() { Error = error };
}

/// <summary>
/// A class and its job (e.g. GLA + PLD) share a level and gear, so they're treated as one "family".
/// Jobs without a base class (DRK, RPR...) are a family on their own.
/// </summary>
internal sealed class ClassFamily
{
    public required string Name { get; init; }
    public required uint[] Members { get; init; }
    public required int Level { get; init; }
    public List<string> GearsetNames { get; } = new();

    /// <summary>Best item level your gearsets for this family have in each slot (rings: the weaker ring).</summary>
    public uint[] Baseline { get; } = new uint[14];

    public bool HasGearset => GearsetNames.Count > 0;
}

/// <summary>
/// Decides what in your Armoury Chest is junk.
/// An item is kept if:
///  * it's saved in a gearset (one physical copy per gearset reference), or
///  * it's on your always-keep list, or
///  * it's a Cosmic Exploration relic tool you haven't finished, or
///  * for some class you've levelled, it's the best piece you own for that slot that the class can
///    wear right now, and it beats what that class's gearset has there (if the class has no gearset,
///    the best piece you own is kept), or
///  * (optional) the same, for gear a few levels above the class's current level.
/// Everything else is junk.
/// </summary>
public sealed unsafe class JunkFinder
{
    private readonly Configuration config;

    public JunkFinder(Configuration config) => this.config = config;

    public IEnumerable<InventoryType> SourceContainers =>
        config.IncludeBags ? GameData.ArmouryContainers.Concat(GameData.Bags) : GameData.ArmouryContainers;

    public SortResult Scan()
    {
        var ps = PlayerState.Instance();
        if (ps == null || !ps->IsLoaded) return SortResult.Fail("Your character isn't loaded yet.");
        var gsModule = RaptureGearsetModule.Instance();
        if (gsModule == null) return SortResult.Fail("Your gearsets aren't loaded yet.");

        var families = BuildFamilies(ps, gsModule);
        var pieces = CollectPieces();
        var result = new SortResult();
        var verdicts = new Dictionary<GearPiece, SortedItem>();

        // 1. Gearset items: hold back as many copies as one gearset uses (2 for a doubled ring).
        //    The copies with the most materia are the ones held back.
        //    Copies you're wearing count first: if your gearset's piece is on you, the spare in the
        //    Armoury Chest isn't needed.
        var (reserved, gearsetsUsing) = GearsetReservations(gsModule);
        var wearing = EquippedCounts();
        foreach (var group in pieces.GroupBy(p => (p.ItemId, p.IsHq)))
        {
            reserved.TryGetValue(group.Key, out var needed);
            var hold = Math.Max(0, needed - wearing.GetValueOrDefault(group.Key));
            if (needed > 0)
                foreach (var p in group) p.HasGearsetCopy = true;
            foreach (var p in group.OrderByDescending(p => p.MateriaCount).Take(hold))
                verdicts[p] = new SortedItem
                {
                    Piece = p, Verdict = Verdict.InGearset,
                    Reason = "In gearset: " + string.Join(", ", gearsetsUsing[group.Key]),
                };
        }

        // 2. Always-keep list.
        foreach (var p in pieces.Where(p => !verdicts.ContainsKey(p) && config.AlwaysKeepItemIds.Contains(p.ItemId)))
            verdicts[p] = new SortedItem { Piece = p, Verdict = Verdict.AlwaysKeep, Reason = "On your always-keep list" };

        // 3. Cosmic Exploration tools that still have stages to go, however low their item level is now.
        //    A finished one gets no special treatment. Either way, say if it's the better tool to use.
        foreach (var p in pieces)
        {
            if (!GameData.TryGetCosmicStage(p.ItemId, out var stage, out var stages)) continue;
            var advice = CosmicAdvice(p, stage, stages, families);
            if (verdicts.TryGetValue(p, out var kept))
                kept.Reason += $". {advice}";
            else if (stage < stages)
                verdicts[p] = new SortedItem { Piece = p, Verdict = Verdict.CosmicTool, Reason = advice };
        }

        // 4. Upgrades: per class family and slot, the best piece it can wear, if it beats the gearset.
        if (config.KeepUpgrades)
        {
            foreach (var fam in families)
            {
                KeepBestFor(fam, pieces, verdicts, fam.Level, upcoming: false);
                if (config.KeepUpcomingLevels > 0)
                    KeepBestFor(fam, pieces, verdicts, fam.Level + config.KeepUpcomingLevels, upcoming: true);
            }
        }

        // 5. Everything else is junk.
        foreach (var p in pieces)
        {
            if (verdicts.TryGetValue(p, out var kept))
            {
                result.Kept.Add(kept);
                continue;
            }
            result.Junk.Add(new SortedItem { Piece = p, Verdict = Verdict.Junk, Reason = JunkReason(p, families) });
        }

        result.Junk.Sort((a, b) => a.Piece.Slot != b.Piece.Slot ? a.Piece.Slot.CompareTo(b.Piece.Slot) : b.Piece.ItemLevel.CompareTo(a.Piece.ItemLevel));
        result.Kept.Sort((a, b) => a.Piece.Slot != b.Piece.Slot ? a.Piece.Slot.CompareTo(b.Piece.Slot) : b.Piece.ItemLevel.CompareTo(a.Piece.ItemLevel));
        return result;
    }

    private static bool CanWear(GearPiece p, ClassFamily fam, int maxLevel) =>
        p.LevelEquip <= maxLevel && fam.Members.Any(m => GameData.CategoryIncludes(p.ClassJobCategory, m));

    private static long Score(GearPiece p) => ((long)p.ItemLevel * 10) + (p.IsHq ? 1 : 0);

    private static void KeepBestFor(ClassFamily fam, List<GearPiece> pieces, Dictionary<GearPiece, SortedItem> verdicts, int maxLevel, bool upcoming)
    {
        // Gearset items count as already-owned gear for this family: an Armoury piece only needs
        // keeping if it beats them. Pieces kept for other reasons still compete (they're staying anyway).
        foreach (var slot in Slot.Sortable)
        {
            var wearable = pieces
                .Where(p => p.Slot == slot && CanWear(p, fam, maxLevel))
                .Where(p => !upcoming || p.LevelEquip > fam.Level)
                .OrderByDescending(Score)
                .ToList();
            if (wearable.Count == 0) continue;

            var take = slot == Slot.RingRight ? 2 : 1;
            var picked = new List<GearPiece>();
            foreach (var p in wearable)
            {
                if (picked.Count >= take) break;
                if (p.IsUnique && picked.Any(x => x.ItemId == p.ItemId)) continue;
                picked.Add(p);
            }

            var baseline = fam.Baseline[slot];
            foreach (var p in picked)
            {
                if (p.ItemLevel <= baseline) continue;
                if (verdicts.ContainsKey(p)) continue;

                string reason;
                if (upcoming)
                    reason = $"For {fam.Name} at Lv{p.LevelEquip} (currently Lv{fam.Level})";
                else if (fam.HasGearset)
                    reason = $"Upgrade for {fam.Name}: i{p.ItemLevel} beats your gearset's i{baseline}";
                else
                    reason = $"Best {Slot.Name(slot).ToLowerInvariant()} you have for {fam.Name} Lv{fam.Level} (no gearset)";

                verdicts[p] = new SortedItem { Piece = p, Verdict = upcoming ? Verdict.Upcoming : Verdict.Upgrade, Reason = reason };
            }
        }
    }

    private static string CosmicAdvice(GearPiece tool, int stage, int stages, List<ClassFamily> families)
    {
        var progress = stage < stages ? $"Cosmic tool, stage {stage} of {stages}" : "Finished Cosmic tool";
        var fam = families.FirstOrDefault(f => CanWear(tool, f, f.Level));
        if (fam == null) return progress;

        var best = BestOtherItemLevel(tool, fam);
        if (tool.ItemLevel > best)
            return $"{progress}: the best tool you have for {fam.Name}, so use it";
        if (tool.ItemLevel == best)
            return $"{progress}: the same item level as your other {fam.Name} tool, so use either";
        return $"{progress}: use your i{best} tool on {fam.Name} for now" + (stage < stages ? ", and keep upgrading this one" : "");
    }

    /// <summary>
    /// The highest item level among your other pieces this class can use in the same slot right now,
    /// counting what you're wearing and what's in your bags as well as the Armoury Chest.
    /// </summary>
    private static uint BestOtherItemLevel(GearPiece piece, ClassFamily fam)
    {
        uint best = 0;
        var im = InventoryManager.Instance();
        foreach (var type in GameData.ArmouryContainers.Concat(GameData.Bags).Append(InventoryType.EquippedItems))
        {
            var c = im->GetInventoryContainer(type);
            if (c == null || !c->IsLoaded) continue;
            for (var i = 0; i < c->Size; i++)
            {
                var it = c->GetInventorySlot(i);
                if (it == null || it->ItemId == 0 || it->ItemId == piece.ItemId) continue;
                if (!GameData.TryGetItem(it->ItemId, out var item)) continue;
                if (item.LevelItem.RowId <= best || item.LevelEquip > fam.Level) continue;
                if (GameData.PrimarySlot(item) != piece.Slot) continue;
                var category = item.ClassJobCategory.RowId;
                if (fam.Members.Any(m => GameData.CategoryIncludes(category, m)))
                    best = item.LevelItem.RowId;
            }
        }
        return best;
    }

    private static string JunkReason(GearPiece p, List<ClassFamily> families)
    {
        var wearers = families.Where(f => CanWear(p, f, f.Level)).ToList();
        if (wearers.Count > 0)
        {
            var best = wearers.OrderByDescending(f => f.Baseline[p.Slot]).First();
            return best.HasGearset
                ? $"Your {best.Name} gearset has better (i{best.Baseline[p.Slot]})"
                : $"You have better for {best.Name}";
        }

        var couldLater = families.Where(f => CanWear(p, f, 999)).ToList();
        if (couldLater.Count > 0)
            return $"Needs Lv{p.LevelEquip}; your {couldLater.OrderByDescending(f => f.Level).First().Name} is Lv{couldLater.Max(f => f.Level)}";

        return "None of your levelled classes can use it";
    }

    private static List<ClassFamily> BuildFamilies(PlayerState* ps, RaptureGearsetModule* gsModule)
    {
        var sheet = Plugin.DataManager.GetExcelSheet<ClassJob>();
        var families = new List<ClassFamily>();

        foreach (var group in sheet.Where(cj => cj.ExpArrayIndex >= 0 && cj.RowId != 0)
                     .GroupBy(cj => cj.ClassJobParent.RowId != 0 ? cj.ClassJobParent.RowId : cj.RowId))
        {
            var members = group.Select(cj => cj.RowId).ToArray();
            var expIndex = group.First().ExpArrayIndex;
            var level = (int)ps->ClassJobLevels[expIndex];
            if (level <= 0) continue;

            // Name a family after its job if it has one (PLD rather than GLA).
            var name = group.OrderByDescending(cj => cj.RowId).First().Abbreviation.ToString();
            families.Add(new ClassFamily { Name = name, Members = members, Level = level });
        }

        foreach (ref var gs in gsModule->Entries)
        {
            if (!gs.Flags.HasFlag(RaptureGearsetModule.GearsetFlag.Exists)) continue;
            var gsClassJob = (uint)gs.ClassJob;
            var fam = families.FirstOrDefault(f => f.Members.Contains(gsClassJob));
            if (fam == null) continue;
            fam.GearsetNames.Add(gs.NameString);

            var levels = new uint[14];
            var i = 0;
            foreach (ref var gi in gs.Items)
            {
                if (i >= levels.Length) break;
                var id = gi.ItemId % 1_000_000;
                if (id != 0 && GameData.TryGetItem(id, out var item))
                    levels[i] = item.LevelItem.RowId;
                i++;
            }

            for (var s = 0; s < levels.Length; s++)
            {
                var value = s == Slot.RingRight ? Math.Min(levels[Slot.RingRight], levels[Slot.RingLeft]) : levels[s];
                fam.Baseline[s] = Math.Max(fam.Baseline[s], value);
            }
        }

        return families;
    }

    private List<GearPiece> CollectPieces()
    {
        var list = new List<GearPiece>();
        var im = InventoryManager.Instance();
        // Bags are always checked for armoire items, since items restored from the glamour
        // dresser can land there.
        var bagsForArmoireOnly = !config.IncludeBags;
        foreach (var type in GameData.ArmouryContainers.Concat(GameData.Bags))
        {
            var isBag = System.Array.IndexOf(GameData.Bags, type) >= 0;
            var c = im->GetInventoryContainer(type);
            if (c == null || !c->IsLoaded) continue;
            for (var s = 0; s < c->Size; s++)
            {
                var it = c->GetInventorySlot(s);
                if (it == null || it->ItemId == 0) continue;
                if (!GameData.TryGetItem(it->ItemId, out var item)) continue;
                var slot = GameData.PrimarySlot(item);
                if (slot < 0) continue;
                if (isBag && bagsForArmoireOnly && !GameData.TryGetArmoireId(it->ItemId, out _)) continue;

                list.Add(new GearPiece
                {
                    ItemId = it->ItemId,
                    IsHq = it->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality),
                    Name = item.Name.ToString(),
                    Icon = item.Icon,
                    ItemLevel = item.LevelItem.RowId,
                    LevelEquip = item.LevelEquip,
                    IsUnique = item.IsUnique,
                    MateriaCount = it->GetMateriaCount(),
                    ClassJobCategory = item.ClassJobCategory.RowId,
                    Slot = slot,
                    Container = type,
                    ContainerSlot = (ushort)s,
                    ArmoireId = GameData.TryGetArmoireId(it->ItemId, out var cab) ? cab : null,
                });
            }
        }
        return list;
    }

    private static Dictionary<(uint, bool), int> EquippedCounts()
    {
        var counts = new Dictionary<(uint, bool), int>();
        var c = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        if (c == null || !c->IsLoaded) return counts;
        for (var i = 0; i < c->Size; i++)
        {
            var it = c->GetInventorySlot(i);
            if (it == null || it->ItemId == 0) continue;
            var key = (it->ItemId, it->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality));
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        return counts;
    }

    private static (Dictionary<(uint, bool), int> Counts, Dictionary<(uint, bool), List<string>> Names) GearsetReservations(RaptureGearsetModule* module)
    {
        var counts = new Dictionary<(uint, bool), int>();
        var names = new Dictionary<(uint, bool), List<string>>();
        foreach (ref var gs in module->Entries)
        {
            if (!gs.Flags.HasFlag(RaptureGearsetModule.GearsetFlag.Exists)) continue;
            var perSet = new Dictionary<(uint, bool), int>();
            foreach (ref var gi in gs.Items)
            {
                if (gi.ItemId == 0) continue;
                var key = (gi.ItemId % 1_000_000, gi.ItemId >= 1_000_000);
                perSet[key] = perSet.GetValueOrDefault(key) + 1;
            }
            var gsName = gs.NameString;
            foreach (var (k, v) in perSet)
            {
                counts[k] = Math.Max(counts.GetValueOrDefault(k), v);
                if (!names.TryGetValue(k, out var list)) names[k] = list = new List<string>();
                if (!list.Contains(gsName)) list.Add(gsName);
            }
        }
        return (counts, names);
    }
}
