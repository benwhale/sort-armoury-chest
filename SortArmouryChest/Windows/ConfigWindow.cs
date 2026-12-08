using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Lumina.Excel.Sheets;

namespace SortArmouryChest.Windows;

public sealed class ConfigWindow : Window
{
    private readonly Plugin plugin;

    public ConfigWindow(Plugin plugin) : base("Sort Armoury Chest Settings###SortArmouryChestConfig")
    {
        this.plugin = plugin;
        Size = new Vector2(460, 400);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        var c = plugin.Configuration;
        var changed = false;

        ImGui.TextDisabled("What counts as worth keeping");
        var v = c.KeepUpgrades;
        if (ImGui.Checkbox("Keep upgrades for classes I've levelled", ref v)) { c.KeepUpgrades = v; changed = true; }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Keep the best piece per slot for each class you've levelled, if it beats\nthat class's gearset (or the best you have, for classes without a gearset).");

        var upcoming = c.KeepUpcomingLevels;
        ImGui.SetNextItemWidth(150);
        if (ImGui.SliderInt("Also keep gear up to this many levels ahead", ref upcoming, 0, 10)) { c.KeepUpcomingLevels = upcoming; changed = true; }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("For classes you're still levelling: keep the best piece you have that\nthey'll be able to wear within this many levels. 0 = off.");

        ImGui.Spacing();
        ImGui.TextDisabled("Where to look and where to send");
        v = c.IncludeBags;
        if (ImGui.Checkbox("Also sort gear in my inventory bags", ref v)) { c.IncludeBags = v; changed = true; }

        v = c.ArmoireOnlyForArmoireItems;
        if (ImGui.Checkbox("Items the armoire accepts only go to the armoire", ref v)) { c.ArmoireOnlyForArmoireItems = v; changed = true; }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("The armoire is free and has no size limit, so don't fill a retainer or the saddlebag with them.");

        var delay = c.MoveDelayMs;
        ImGui.SetNextItemWidth(150);
        if (ImGui.SliderInt("Delay between moves (ms)", ref delay, 100, 2000)) { c.MoveDelayMs = delay; changed = true; }

        ImGui.Separator();
        ImGui.Text("Always keep (right-click an item in the list to add):");
        using (var list = ImRaii.Child("keep", new Vector2(0, 0), true))
        {
            if (list)
            {
                var sheet = Plugin.DataManager.GetExcelSheet<Item>();
                foreach (var id in c.AlwaysKeepItemIds.ToList())
                {
                    var name = sheet.TryGetRow(id, out var row) ? row.Name.ToString() : $"#{id}";
                    if (ImGui.SmallButton($"x##{id}"))
                    {
                        c.AlwaysKeepItemIds.Remove(id);
                        changed = true;
                    }
                    ImGui.SameLine();
                    ImGui.Text(name);
                }
            }
        }

        if (changed)
        {
            c.Save();
            plugin.MainWindow.Refresh();
        }
    }
}
