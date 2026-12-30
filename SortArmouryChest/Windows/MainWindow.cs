using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using SortArmouryChest.Sorting;

namespace SortArmouryChest.Windows;

public sealed class MainWindow : Window
{
    private readonly Plugin plugin;
    private SortResult? result;
    private List<DresserEntry>? dresserItems;
    private string? dresserError;
    private DestinationKind? chosen;
    private bool wasDresserOpen;
    private string lastDestinations = "";

    /// <summary>Items you've unticked. Kept across rescans, since clearing out can take several goes.</summary>
    private readonly HashSet<(uint ItemId, bool IsHq)> unticked = new();

    public MainWindow(Plugin plugin) : base("Sort Armoury Chest###SortArmouryChestMain")
    {
        this.plugin = plugin;
        Size = new Vector2(760, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        plugin.Mover.Finished += Refresh;
    }

    public override void OnOpen() => Refresh();

    public void Refresh()
    {
        try
        {
            result = plugin.Finder.Scan();
        }
        catch (System.Exception e)
        {
            Plugin.Log.Error(e, "Scan failed");
            result = SortResult.Fail($"Something went wrong scanning your gear: {e.Message}");
        }

        dresserItems = Dresser.IsOpen ? Dresser.ArmoireCandidates(out dresserError) : null;
    }

    public override void Draw()
    {
        // Rescan when a destination window or the dresser opens/closes, so the list always matches.
        var open = string.Join(",", Destinations.Open());
        var dresserOpen = Dresser.IsOpen;
        if (!plugin.Mover.IsRunning && (open != lastDestinations || dresserOpen != wasDresserOpen))
        {
            if (open != lastDestinations) chosen = null; // go back to preferring a window that's open
            lastDestinations = open;
            wasDresserOpen = dresserOpen;
            Refresh();
        }

        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs) return;

        using (var tab = ImRaii.TabItem("Armoury Chest"))
        {
            if (tab) DrawArmouryTab();
        }

        using (var tab = ImRaii.TabItem("Glamour dresser → armoire"))
        {
            if (tab) DrawDresserTab();
        }
    }

    // ------------------------------------------------------------------------------------------

    private void DrawArmouryTab()
    {
        if (result == null) Refresh();
        var r = result!;
        if (r.Error != null)
        {
            ImGui.TextColored(ImGuiColors.DalamudOrange, r.Error);
            if (ImGui.Button("Try again")) Refresh();
            return;
        }

        // Destination picker.
        var openDest = Destinations.Open().ToList();
        if (chosen is not { } dest || !openDest.Contains(dest))
            chosen = dest = openDest[0]; // the inventory is always there

        ImGui.Text("Move to:");
        foreach (var d in openDest)
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(Destinations.Name(d), dest == d)) chosen = dest = d;
        }
        var freeSlots = Destinations.FreeSlots(dest);
        if (dest != DestinationKind.Armoire)
        {
            ImGui.SameLine();
            ImGui.TextDisabled($"({freeSlots} free slots)");
        }

        var cfg = plugin.Configuration;
        var selected = Movable(r, dest);

        string? blocked = null;
        if (dest == DestinationKind.Inventory && !plugin.Mover.IsRunning) // the list is only rescanned when a run ends
        {
            blocked = Destinations.InventoryBlockedBy();
            if (blocked != null)
                ImGui.TextColored(ImGuiColors.DalamudYellow, $"Can't move items while {blocked}.");
            else if (selected.Count > freeSlots)
                ImGui.TextColored(ImGuiColors.DalamudYellow,
                    $"{selected.Count} selected, but only {freeSlots} fit. Deal with those, then come back for the rest.");
            else if (openDest.Count == 1)
                ImGui.TextDisabled("Or open the armoire, a retainer's inventory or your chocobo saddlebag to move items straight there.");
            selected = selected.Take(freeSlots).ToList();
        }

        // Action row.
        var running = plugin.Mover.IsRunning;
        using (ImRaii.Disabled(running || blocked != null || selected.Count == 0))
        {
            if (ImGui.Button($"Move {selected.Count} to {Destinations.Name(dest)}###move"))
                StartMove(selected, dest);
        }
        ImGui.SameLine();
        if (running)
        {
            if (ImGui.Button("Stop")) plugin.Mover.Abort("stopped by you");
        }
        else if (ImGui.Button("Refresh"))
        {
            Refresh();
        }
        ImGui.SameLine();
        if (ImGui.Button("Select all")) r.Junk.ForEach(j => unticked.Remove(Key(j.Piece)));
        ImGui.SameLine();
        if (ImGui.Button("Select none")) r.Junk.ForEach(j => unticked.Add(Key(j.Piece)));
        ImGui.SameLine();
        if (ImGui.Button("Settings")) plugin.ConfigWindow.Toggle();

        using (ImRaii.Disabled(running || Destinations.InventoryBlockedBy() != null))
        {
            if (ImGui.Button("Sort Armoury Chest")) ArmourySort.Run();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Puts every Armoury Chest tab in order, highest item level first.\nThis replaces any order you've arranged by hand.");
        ImGui.SameLine();
        var sortAfter = cfg.SortAfterMove;
        if (ImGui.Checkbox("Sort after moving items", ref sortAfter))
        {
            cfg.SortAfterMove = sortAfter;
            cfg.Save();
        }

        DrawStatus();
        ImGui.Separator();

        // Junk table.
        ImGui.Text($"Not needed ({r.Junk.Count})");
        ImGui.SameLine();
        ImGui.TextDisabled("Not in a gearset and not an upgrade for any class you've levelled.");

        var tableHeight = ImGui.GetContentRegionAvail().Y - (ImGui.GetFrameHeightWithSpacing() * 1.5f);
        using (var table = ImRaii.Table("junk", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.Resizable,
                   new Vector2(0, tableHeight * 0.65f)))
        {
            if (table)
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, 24 * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 3);
                ImGui.TableSetupColumn("Slot", ImGuiTableColumnFlags.WidthFixed, 75 * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Why", ImGuiTableColumnFlags.WidthStretch, 3);
                ImGui.TableSetupColumn("Destination", ImGuiTableColumnFlags.WidthStretch, 2);
                ImGui.TableHeadersRow();

                foreach (var j in r.Junk)
                {
                    using var id = ImRaii.PushId($"{j.Piece.Container}-{j.Piece.ContainerSlot}");
                    var refusal = Destinations.CannotAccept(dest, j.Piece, cfg.ArmoireOnlyForArmoireItems);

                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    using (ImRaii.Disabled(refusal != null))
                    {
                        var sel = !unticked.Contains(Key(j.Piece));
                        if (ImGui.Checkbox("##sel", ref sel))
                        {
                            if (sel) unticked.Remove(Key(j.Piece));
                            else unticked.Add(Key(j.Piece));
                        }
                    }

                    ImGui.TableNextColumn();
                    DrawPiece(j.Piece);
                    if (ImGui.BeginPopupContextItem("ctx"))
                    {
                        if (ImGui.Selectable("Always keep this item"))
                        {
                            cfg.AlwaysKeepItemIds.Add(j.Piece.ItemId);
                            cfg.Save();
                            Refresh();
                        }
                        ImGui.EndPopup();
                    }

                    ImGui.TableNextColumn();
                    ImGui.Text(Slot.Name(j.Piece.Slot));
                    ImGui.TableNextColumn();
                    ImGui.TextWrapped(j.Reason);
                    ImGui.TableNextColumn();
                    if (refusal != null)
                        ImGui.TextDisabled(refusal);
                    else
                        ImGui.TextColored(ImGuiColors.HealerGreen, Destinations.Name(dest));
                    if (dest == DestinationKind.Inventory && j.Piece.ArmoireId != null)
                        ImGui.TextDisabled("The armoire takes this");
                }
            }
        }

        // Kept items, collapsed by default.
        if (ImGui.CollapsingHeader($"Keeping ({r.Kept.Count})"))
        {
            using var table = ImRaii.Table("kept", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH,
                new Vector2(0, ImGui.GetContentRegionAvail().Y));
            if (table)
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 3);
                ImGui.TableSetupColumn("Slot", ImGuiTableColumnFlags.WidthFixed, 75 * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Why", ImGuiTableColumnFlags.WidthStretch, 4);
                ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, 60 * ImGuiHelpers.GlobalScale);
                ImGui.TableHeadersRow();
                foreach (var k in r.Kept)
                {
                    using var id = ImRaii.PushId($"k-{k.Piece.Container}-{k.Piece.ContainerSlot}");
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    DrawPiece(k.Piece);
                    ImGui.TableNextColumn();
                    ImGui.Text(Slot.Name(k.Piece.Slot));
                    ImGui.TableNextColumn();
                    ImGui.TextWrapped(k.Reason);
                    ImGui.TableNextColumn();
                    if (k.Verdict == Verdict.AlwaysKeep && ImGui.SmallButton("Unkeep"))
                    {
                        cfg.AlwaysKeepItemIds.Remove(k.Piece.ItemId);
                        cfg.Save();
                        Refresh();
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------------------------------

    private void DrawDresserTab()
    {
        ImGui.TextWrapped(
            "Items in your glamour dresser that the armoire also accepts. The armoire is free and has no " +
            "size limit, so taking these out frees dresser space. Restoring is free. Afterwards, open the " +
            "armoire and use the Armoury Chest tab to store them.");
        ImGui.Spacing();

        if (!Dresser.IsOpen)
        {
            ImGui.TextColored(ImGuiColors.DalamudYellow, "Open the glamour dresser (in an inn room) to use this.");
            return;
        }

        if (dresserItems == null) Refresh();
        if (dresserError != null)
        {
            ImGui.TextColored(ImGuiColors.DalamudOrange, dresserError);
            return;
        }

        var items = dresserItems!;
        var selected = items.Where(i => i.Selected).ToList();
        var running = plugin.Mover.IsRunning;

        using (ImRaii.Disabled(running || selected.Count == 0))
        {
            if (ImGui.Button($"Take {selected.Count} out of the dresser###restore"))
                plugin.Mover.StartRestore(selected, plugin.Configuration.MoveDelayMs);
        }
        ImGui.SameLine();
        if (running)
        {
            if (ImGui.Button("Stop")) plugin.Mover.Abort("stopped by you");
        }
        else if (ImGui.Button("Refresh"))
        {
            Refresh();
        }
        ImGui.SameLine();
        if (ImGui.Button("Select all")) items.ForEach(i => i.Selected = true);
        ImGui.SameLine();
        if (ImGui.Button("Select none")) items.ForEach(i => i.Selected = false);

        DrawStatus();
        ImGui.TextDisabled("Restored items need free space in your inventory or Armoury Chest. Dyes aren't kept in the armoire.");
        ImGui.Separator();

        if (items.Count == 0)
        {
            ImGui.Text("Nothing in your dresser needs to move. Everything the armoire accepts is already there.");
            return;
        }

        using var table = ImRaii.Table("dresser", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH,
            new Vector2(0, ImGui.GetContentRegionAvail().Y));
        if (!table) return;
        ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, 24 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Item");
        foreach (var e in items)
        {
            using var id = ImRaii.PushId((int)e.Index);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var sel = e.Selected;
            if (ImGui.Checkbox("##sel", ref sel)) e.Selected = sel;
            ImGui.TableNextColumn();
            DrawIcon(e.Icon, e.IsHq);
            ImGui.SameLine();
            ImGui.Text(e.IsHq ? $"{e.Name} " : e.Name);
        }
    }

    // ------------------------------------------------------------------------------------------

    private void DrawStatus()
    {
        var m = plugin.Mover;
        if (string.IsNullOrEmpty(m.Status)) return;
        ImGui.TextDisabled(m.Status);
        if (m.Failed.Count > 0 && !m.IsRunning)
        {
            ImGui.SameLine();
            ImGui.TextColored(ImGuiColors.DalamudOrange, $"({m.Failed.Count} skipped, hover for details)");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(string.Join("\n", m.Failed.Take(30)));
        }
    }

    private static (uint, bool) Key(GearPiece p) => (p.ItemId, p.IsHq);

    /// <summary>The ticked items this destination would take.</summary>
    private List<SortedItem> Movable(SortResult r, DestinationKind dest) => r.Junk
        .Where(j => !unticked.Contains(Key(j.Piece)) &&
                    Destinations.CannotAccept(dest, j.Piece, plugin.Configuration.ArmoireOnlyForArmoireItems) == null)
        .ToList();

    /// <summary>
    /// The list may be out of date by the time you click (you might have saved a gearset since), so
    /// scan again and only move what was on screen and still isn't needed.
    /// </summary>
    private void StartMove(List<SortedItem> shown, DestinationKind dest)
    {
        Refresh();
        if (result is not { Error: null } fresh) return;
        var stillThere = Movable(fresh, dest).Select(j => Place(j.Piece)).ToHashSet();
        var pieces = shown.Select(j => j.Piece).Where(p => stillThere.Contains(Place(p))).ToList();
        plugin.Mover.StartStore(pieces, dest, plugin.Configuration.MoveDelayMs);

        static (uint, bool, FFXIVClientStructs.FFXIV.Client.Game.InventoryType, ushort) Place(GearPiece p) =>
            (p.ItemId, p.IsHq, p.Container, p.ContainerSlot);
    }

    private static void DrawPiece(GearPiece p)
    {
        DrawIcon(p.Icon, p.IsHq);
        ImGui.SameLine();
        ImGui.TextColored(ImGuiColors.DalamudGrey, $"i{p.ItemLevel}");
        ImGui.SameLine();
        ImGui.Text(p.DisplayName);
        if (ImGui.IsItemHovered())
        {
            var where = p.Container.ToString().Replace("Armory", "Armoury: ").Replace("Inventory", "Bag ");
            ImGui.SetTooltip($"Lv{p.LevelEquip}  ·  {where} slot {p.ContainerSlot + 1}" +
                             (p.MateriaCount > 0 ? $"\n{p.MateriaCount} materia melded" : "") +
                             "\nRight-click: always keep");
        }
    }

    private static void DrawIcon(ushort icon, bool hq)
    {
        var size = new Vector2(ImGui.GetTextLineHeight());
        var tex = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(icon, hq)).GetWrapOrEmpty();
        ImGui.Image(tex.Handle, size);
    }
}
