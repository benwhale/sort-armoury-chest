using System;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace SortArmouryChest.Sorting;

/// <summary>
/// Puts the Armoury Chest in order with the game's own /itemsort command, highest item level first.
/// </summary>
public static unsafe class ArmourySort
{
    private static readonly string[] Commands =
    [
        "/itemsort clear armoury", // conditions add up, so start from none
        "/itemsort condition armoury ilv des",
        "/itemsort execute armoury",
    ];

    public static void Run() => Plugin.Framework.RunOnFrameworkThread(() =>
    {
        if (Destinations.InventoryBlockedBy() != null) return;
        try
        {
            foreach (var command in Commands) Send(command);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Couldn't sort the Armoury Chest");
        }
    });

    private static void Send(string command)
    {
        var text = Utf8String.FromString(command);
        try
        {
            UIModule.Instance()->ProcessChatBoxEntry(text);
        }
        finally
        {
            text->Dtor(true);
        }
    }
}
