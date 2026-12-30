using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace SortArmouryChest;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Keep the best piece per slot for each class you've levelled when it beats that class's gearset.</summary>
    public bool KeepUpgrades { get; set; } = true;

    /// <summary>
    /// Also count gear up to this many levels above a class's current level as useful
    /// (for classes you're still levelling). 0 = only gear you can wear right now.
    /// </summary>
    public int KeepUpcomingLevels { get; set; } = 0;

    /// <summary>Also sort gear sitting in your four inventory bags, not just the Armoury Chest.</summary>
    public bool IncludeBags { get; set; } = false;

    /// <summary>Items the armoire accepts only ever go to the armoire, never a retainer or the saddlebag.</summary>
    public bool ArmoireOnlyForArmoireItems { get; set; } = true;

    /// <summary>Sort the Armoury Chest when a run that moved items out of it finishes.</summary>
    public bool SortAfterMove { get; set; } = false;

    /// <summary>Item ids that are never treated as junk.</summary>
    public HashSet<uint> AlwaysKeepItemIds { get; set; } = new();

    /// <summary>Delay between individual moves, in milliseconds.</summary>
    public int MoveDelayMs { get; set; } = 300;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
