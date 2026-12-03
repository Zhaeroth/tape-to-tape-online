#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.IO;
using T2TOnline.Core.Campaign;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Startup;

namespace T2TOnline.Plugin.Campaign;

/// <summary>
/// The co-op save slots (D46: players choose a co-op save slot before a session starts, so their own saves are never
/// overwritten). While hosting, the game's run file is the chosen slot's file
/// (<c>%LOCALAPPDATA%\T2T Online\coop\coop-&lt;n&gt;.es3</c>) instead of the solo run's <c>RunDataV2.es3</c>, so a co-op run
/// never replaces the host's solo run and can be continued later with the same friends. <see cref="RunSync"/> switches the
/// game over at the title screen; this reads the slots for the lobby's Save row (and the developer's F1 panel) and changes the chosen one.
/// </summary>
internal static class CoopSlots
{
    /// <summary>The number of co-op slots.</summary>
    public const int Count = 3;

    // Each slot's last reading, kept while its file's size and last write stay the same (the panel asks every few seconds).
    private static readonly Dictionary<int, (SaveStamp Stamp, CoopSlotInfo Info)> Known = new();

    /// <summary>The slot co-op runs are kept in (the CoopSlot setting).</summary>
    public static int Selected => ModSettings.CoopSlot;

    /// <summary>
    /// Each slot, for the panel: whether a run is in it (one the game can continue), its squad, act, floor and when it was
    /// saved. A slot's file is read again only when its size or last write changed.
    /// </summary>
    public static IReadOnlyList<CoopSlotInfo> Describe()
    {
        var slots = new List<CoopSlotInfo>(Count);
        for (int slot = 1; slot <= Count; slot++)
        {
            slots.Add(DescribeSlot(slot));
        }

        return slots;
    }

    /// <summary>One slot as <see cref="Describe"/> gives it (the lobby's save row asks often: its file's read again only when its stamp changed).</summary>
    public static CoopSlotInfo DescribeOne(int slot) => DescribeSlot(slot);

    /// <summary>
    /// Makes <paramref name="slot"/> the co-op slot: any time outside hosting, or at the title screen (with nothing open on
    /// it) while hosting or while a co-op run is the game's run. False, with why, when it can't; the reason reads on after
    /// "Slot N wasn't selected: ". Saved in the mod's settings.
    /// </summary>
    public static bool TrySelect(int slot, out string problem)
    {
        if (slot is < 1 or > Count)
        {
            problem = $"there are only slots 1 to {Count}";
            return false;
        }

        int before = Selected;
        RunSync? sync = RunSync.Instance;
        if (slot != before && sync != null && !sync.CanChangeCoopSlot(out problem))
        {
            return false;
        }

        if (slot != before && !ModSettings.TrySetCoopSlot(slot))
        {
            problem = "the mod's settings aren't loaded";
            return false;
        }

        problem = string.Empty;
        if (slot != before)
        {
            ModLog.Info($"Co-op slots: slot {slot} is the co-op slot now (it was slot {before}).");
            sync?.CoopSlotChanged();
        }

        return true;
    }

    private static CoopSlotInfo DescribeSlot(int slot)
    {
        string path = CampaignFiles.RunFileFor(slot); // a campaign tour's own run file while it stands in for the slots
        var empty = new CoopSlotInfo(slot, false, string.Empty, 0, 0, DateTime.MinValue);
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0)
            {
                Known.Remove(slot);
                return empty;
            }

            var stamp = new SaveStamp(true, file.Length, file.LastWriteTimeUtc);
            if (Known.TryGetValue(slot, out (SaveStamp Stamp, CoopSlotInfo Info) known) && known.Stamp == stamp)
            {
                return known.Info;
            }

            CoopSlotInfo info = Summarize(slot, path, file);
            Known[slot] = (stamp, info);
            return info;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Known.Remove(slot);
            ModLog.Warn($"Co-op slots: couldn't read slot {slot} ({CampaignFiles.ErrorText(ex)}).");
            return new CoopSlotInfo(slot, true, "a run", 0, 0, DateTime.MinValue);
        }
    }

    private static CoopSlotInfo Summarize(int slot, string path, FileInfo file)
    {
        if (file.Length > RunCheckpoint.MaxPartBytes)
        {
            return new CoopSlotInfo(slot, true, "a run", 0, 0, file.LastWriteTime);
        }

        byte[] bytes = CampaignFiles.ReadShared(path);
        if (!RunFileSummary.TryRead(bytes, out RunFileSummary? run) || run == null || run.SquadId.Length == 0)
        {
            return new CoopSlotInfo(slot, true, "a run", 0, 0, file.LastWriteTime);
        }

        // A lost run stays in its file until the game deletes it, but the game won't continue it.
        return run.Failed
            ? new CoopSlotInfo(slot, false, string.Empty, 0, 0, file.LastWriteTime)
            : new CoopSlotInfo(slot, true, CampaignGame.SquadName(run.SquadId), run.Act, run.Floor, file.LastWriteTime, run.SquadId);
    }
}

/// <summary>One co-op slot: whether a run is in it, and that run's squad, act and floor, and when it was saved. <paramref name="SquadId"/> is the squad's id, which each PC names in its own language (empty when not known).</summary>
internal sealed record CoopSlotInfo(int Slot, bool HasRun, string Squad, int Act, int Floor, DateTime SavedAt, string SquadId = "");
#endif
