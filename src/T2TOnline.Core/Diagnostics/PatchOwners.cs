using System;
using System.Collections.Generic;

namespace T2TOnline.Core.Diagnostics;

/// <summary>
/// Which Harmony owners are the mod's, for the patch audit at start-up and at the session's end (every method the mod
/// patched must be a patch target in the hook lists, so the offline check of each game build has read it for folding):
/// the plugin's own instance, which MelonLoader names after the assembly and the mod, and every instance the mod makes
/// itself, each named <see cref="Prefix"/> and a part (client mode, the save guard, the player markers, the team seats;
/// the mixed install's housekeeping as <c>T2TOnline.Housekeeping</c>). Another mod's patches, and MelonLoader's own, are
/// never the mod's.
/// </summary>
public static class PatchOwners
{
    /// <summary>The start of the id of every Harmony instance the mod makes itself, in any case.</summary>
    public const string Prefix = "t2tonline.";

    /// <summary>True when <paramref name="owner"/> is the plugin's own instance (<paramref name="pluginId"/>) or one the mod made.</summary>
    public static bool IsMods(string? owner, string pluginId) =>
        owner is not null && (string.Equals(owner, pluginId, StringComparison.Ordinal) || owner.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when any of a patched method's <paramref name="owners"/> is the mod's (null: no patch info, not the mod's).</summary>
    public static bool AnyIsMods(IEnumerable<string>? owners, string pluginId)
    {
        if (owners is null)
        {
            return false;
        }

        foreach (string owner in owners)
        {
            if (IsMods(owner, pluginId))
            {
                return true;
            }
        }

        return false;
    }
}
