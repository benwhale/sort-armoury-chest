using System;
using System.Collections.Generic;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace SortArmouryChest.Sorting;

/// <summary>
/// Moves items one at a time, the same way Artisan and AutoRetainer do: issue one move, wait for
/// the game to confirm it, then the next. An item that won't move after a couple of tries is
/// skipped and reported rather than stopping the whole run.
/// Two kinds of job: "store" (Armoury → armoire / retainer / saddlebag / inventory) and "restore"
/// (glamour dresser → your inventory, so the item can then go to the armoire).
/// </summary>
public sealed unsafe class MoveQueue
{
    private const int MaxAttempts = 2;
    private static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(3);

    private abstract class Job
    {
        public int Attempts;
        public DateTime IssuedAt = DateTime.MinValue;
        public abstract string Name { get; }
        public abstract bool StillPossible(out string why);
        public abstract bool IsDone();
        public abstract bool Issue(out string? error);
    }

    private sealed class StoreJob : Job
    {
        public required GearPiece Piece { get; init; }
        public required DestinationKind Destination { get; init; }
        public ulong RetainerId { get; init; }
        private InventoryType? issuedFrom;
        private ushort issuedSlot;

        public override string Name => Piece.Name;

        public override bool StillPossible(out string why)
        {
            why = "";
            if (!Destinations.IsOpen(Destination)) { why = $"the {Destinations.Name(Destination).ToLowerInvariant()} window was closed"; return false; }
            if (Destination == DestinationKind.Inventory && Destinations.InventoryBlockedBy() is { } blocked) { why = blocked; return false; }
            if (Destination == DestinationKind.Retainer && Destinations.ActiveRetainerId() != RetainerId) { why = "the retainer changed"; return false; }
            return true;
        }

        public override bool IsDone()
        {
            if (Destination == DestinationKind.Armoire && Piece.ArmoireId is { } cab && UIState.Instance()->Cabinet.IsItemInCabinet(cab))
                return true;
            // For moves: the slot we moved from no longer holds this item.
            return issuedFrom is { } from && !Matches(InventoryManager.Instance()->GetInventorySlot(from, issuedSlot), Piece);
        }

        public override bool Issue(out string? error)
        {
            error = null;
            if (!TryLocate(Piece, out var srcType, out var srcSlot))
            {
                error = "it moved since the list was made (refresh and try again)";
                return false;
            }

            if (Destination == DestinationKind.Armoire)
            {
                issuedFrom = srcType;
                issuedSlot = srcSlot;
                Plugin.Log.Debug($"StoreCabinetItem({Piece.ArmoireId}) for {Piece.Name}");
                if (!UIState.Instance()->Cabinet.StoreCabinetItem(Piece.ArmoireId!.Value))
                {
                    error = "the game refused to store it";
                    return false;
                }
                return true;
            }

            if (!Destinations.TryFindFreeSlot(Destination, out var dstType, out var dstSlot))
            {
                error = $"the {Destinations.Name(Destination).ToLowerInvariant()} is full";
                return false;
            }

            issuedFrom = srcType;
            issuedSlot = srcSlot;
            Plugin.Log.Debug($"MoveItemSlot {srcType}[{srcSlot}] -> {dstType}[{dstSlot}] ({Piece.Name})");
            InventoryManager.Instance()->MoveItemSlot(srcType, srcSlot, dstType, dstSlot, true);
            return true;
        }
    }

    private sealed class RestoreJob : Job
    {
        public required DresserEntry Entry { get; init; }
        public override string Name => Entry.Name;

        public override bool StillPossible(out string why)
        {
            why = "";
            if (!Dresser.IsOpen) { why = "the glamour dresser was closed"; return false; }
            return true;
        }

        // Done once that dresser slot no longer holds the item.
        public override bool IsDone() => Dresser.ItemAt(Entry.Index) != Entry.RawItemId;

        public override bool Issue(out string? error)
        {
            error = null;
            if (Dresser.ItemAt(Entry.Index) != Entry.RawItemId)
            {
                error = "it's no longer in that dresser slot";
                return false;
            }
            Plugin.Log.Debug($"RestorePrismBoxItem({Entry.Index}) for {Entry.Name}");
            if (!MirageManager.Instance()->RestorePrismBoxItem(Entry.Index))
            {
                error = "the game refused (no free space, or you already have this unique item)";
                return false;
            }
            return true;
        }
    }

    private readonly Queue<Job> jobs = new();
    private DateTime nextActionAt = DateTime.MinValue;
    private int delayMs = 300;

    public bool IsRunning => jobs.Count > 0;
    public int Remaining => jobs.Count;
    public int Done { get; private set; }
    public List<string> Failed { get; } = new();
    public string Status { get; private set; } = "";

    /// <summary>Raised when a run finishes (or stops), so windows can rescan.</summary>
    public event Action? Finished;

    /// <summary>Raised with the number moved when a "store" run gets to the end (not when it's stopped).</summary>
    public event Action<int>? StoreCompleted;

    private bool storing;

    public void StartStore(IEnumerable<GearPiece> pieces, DestinationKind destination, int moveDelayMs)
    {
        Reset(moveDelayMs);
        storing = true;
        var retainer = Destinations.ActiveRetainerId();
        foreach (var p in pieces)
            jobs.Enqueue(new StoreJob { Piece = p, Destination = destination, RetainerId = retainer });
        Status = jobs.Count > 0 ? $"Moving to {Destinations.Name(destination).ToLowerInvariant()}..." : "Nothing to move.";
    }

    public void StartRestore(IEnumerable<DresserEntry> entries, int moveDelayMs)
    {
        Reset(moveDelayMs);
        foreach (var e in entries)
            jobs.Enqueue(new RestoreJob { Entry = e });
        Status = jobs.Count > 0 ? "Taking items out of the glamour dresser..." : "Nothing to take out.";
    }

    private void Reset(int moveDelayMs)
    {
        jobs.Clear();
        storing = false;
        Done = 0;
        Failed.Clear();
        delayMs = Math.Clamp(moveDelayMs, 100, 2000);
        nextActionAt = DateTime.UtcNow;
    }

    public void Abort(string reason)
    {
        if (jobs.Count == 0) return;
        jobs.Clear();
        Status = $"Stopped: {reason}. Moved {Done}.";
        Plugin.Chat.PrintError($"[SortArmouryChest] Stopped: {reason}.");
        Finished?.Invoke();
    }

    public void OnUpdate(IFramework framework)
    {
        if (jobs.Count == 0 || DateTime.UtcNow < nextActionAt) return;
        var job = jobs.Peek();

        if (!job.StillPossible(out var why)) { Abort(why); return; }

        if (job.IssuedAt != DateTime.MinValue && job.IsDone())
        {
            jobs.Dequeue();
            Done++;
            Next();
            return;
        }

        if (job.IssuedAt != DateTime.MinValue && DateTime.UtcNow - job.IssuedAt < ConfirmTimeout) return;

        if (job.Attempts >= MaxAttempts)
        {
            Skip(job, "the game didn't confirm the move");
            return;
        }

        job.Attempts++;
        job.IssuedAt = DateTime.UtcNow;
        if (!job.Issue(out var error))
        {
            Skip(job, error ?? "unknown error");
            return;
        }
        Status = $"{job.Name} ({Done + 1} of {Done + Failed.Count + jobs.Count})";
    }

    private void Skip(Job job, string reason)
    {
        jobs.Dequeue();
        Failed.Add($"{job.Name}: {reason}");
        Plugin.Log.Warning($"Skipped {job.Name}: {reason}");
        Next();
    }

    private void Next()
    {
        nextActionAt = Pace.Next(delayMs);
        if (jobs.Count > 0) return;

        Status = Failed.Count == 0 ? $"Done: moved {Done}." : $"Done: moved {Done}, skipped {Failed.Count}.";
        Plugin.Chat.Print($"[SortArmouryChest] {Status}");
        if (storing) StoreCompleted?.Invoke(Done);
        Finished?.Invoke();
    }

    private static bool Matches(InventoryItem* it, GearPiece p) =>
        it != null && it->ItemId == p.ItemId &&
        it->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality) == p.IsHq &&
        it->GetMateriaCount() == p.MateriaCount;

    /// <summary>
    /// The item must still be exactly where the scan saw it. If it has moved we skip it rather than
    /// hunt for another copy, which could be the one a gearset uses.
    /// </summary>
    private static bool TryLocate(GearPiece p, out InventoryType type, out ushort slot)
    {
        type = p.Container;
        slot = p.ContainerSlot;
        return Matches(InventoryManager.Instance()->GetInventorySlot(p.Container, p.ContainerSlot), p);
    }
}
