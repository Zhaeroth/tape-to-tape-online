#if HAS_INTEROP
using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader.Utils;
using T2TOnline.Core.Campaign;
using T2TOnline.Plugin.Diagnostics;

namespace T2TOnline.Plugin.Campaign;

/// <summary>
/// The mod's own campaign files. Absolute paths: Easy Save keeps an absolute path as it is (its <c>FullPath</c>), so the
/// game reads and writes these instead of files in its own save folder.
/// <list type="bullet">
/// <item>What must outlive the game folder (a reinstall, or the mod's uninstall, deletes UserData): the co-op slots and the
/// save backups, in <c>%LOCALAPPDATA%\T2T Online</c>.</item>
/// <item>What lasts only a session: the host's run on a friend's PC, under <c>UserData\T2TOnline\campaign</c>.</item>
/// </list>
/// </summary>
internal static class CampaignFiles
{
    /// <summary>The suffix of a file the mod is still writing; it's moved into place once whole.</summary>
    public const string PartSuffix = T2TOnline.Core.Diagnostics.ModTemporaries.PartSuffix;

    /// <summary>How <see cref="DataFolder"/> is named in logs and on screen (without the player's user name).</summary>
    public const string DataFolderLabel = @"%LOCALAPPDATA%\T2T Online";

    private static string? _dataFolder;

    /// <summary>The mod's folder in UserData (logs, the friend's copy of the host's run, the check tours).</summary>
    public static string ModFolder => Path.Combine(MelonEnvironment.UserDataDirectory, "T2TOnline");

    /// <summary>
    /// The mod's folder outside the game folder, <c>%LOCALAPPDATA%\T2T Online</c>: the co-op slots and the backups, which
    /// must survive the game folder being cleared. On a PC without a local application data folder, <see cref="ModFolder"/>.
    /// </summary>
    public static string DataFolder => _dataFolder ??= FindDataFolder();

    /// <summary>Where the host's run lives on a friend's PC.</summary>
    public static string CampaignFolder => Path.Combine(ModFolder, "campaign");

    /// <summary>Where the co-op slots live.</summary>
    public static string SlotsFolder => Path.Combine(DataFolder, "coop");

    /// <summary>Where save backups go.</summary>
    public static string BackupsFolder => Path.Combine(DataFolder, "backups");

    /// <summary>A friend's copy of the host's run (D41): the game loads it in place of the friend's own run file.</summary>
    public static string HostRunPath => Path.Combine(CampaignFolder, "HostRun.es3");

    /// <summary>Co-op slot <paramref name="slot"/>'s run file.</summary>
    public static string SlotPath(int slot) => Path.Combine(SlotsFolder, $"coop-{slot}.es3");

    /// <summary>Co-op slot <paramref name="slot"/>'s file as logs and the panel name it.</summary>
    public static string SlotLabel(int slot) => $@"{DataFolderLabel}\coop\coop-{slot}.es3";

    /// <summary>
    /// The run file co-op slot <paramref name="slot"/>'s runs are played in: the slot's own file, or, while a campaign check
    /// tour has set one, the tour's own run file for every slot (<see cref="NativeLobby.TourHolds.RunFile"/>), so the
    /// player's slots are never touched. <see cref="SlotPath"/> stays the slot's own file (backups and restores use it).
    /// </summary>
    public static string RunFileFor(int slot) => NativeLobby.TourHolds.RunFile ?? SlotPath(slot);

    /// <summary><see cref="RunFileFor"/> as logs name it.</summary>
    public static string RunFileLabel(int slot) => NativeLobby.TourHolds.RunFile is { } tour ? DevOutput.Label(tour) : SlotLabel(slot);

    /// <summary>True for an absolute path: the game itself only ever names its save files, so an absolute one is the mod's.</summary>
    public static bool IsAbsolute(string? path) => !string.IsNullOrEmpty(path) && Path.IsPathRooted(path);

    /// <summary>True for a path inside one of the mod's folders (<see cref="ModFolder"/> or <see cref="DataFolder"/>).</summary>
    public static bool IsModPath(string? path)
    {
        if (!IsAbsolute(path))
        {
            return false;
        }

        string full = Path.GetFullPath(path!);
        return IsInside(full, ModFolder) || IsInside(full, DataFolder);
    }

    /// <summary>
    /// An exception's message for the log, with the folders that would name the player (their profile, the game's save
    /// folder, the game folder) replaced by placeholders. Never throws.
    /// </summary>
    public static string ErrorText(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        try
        {
            return SavePathText.Redact(ex.Message, new[]
            {
                new KeyValuePair<string, string>(UnityEngine.Application.persistentDataPath, "<save folder>"),
                new KeyValuePair<string, string>(MelonEnvironment.GameRootDirectory, "<game folder>"),
                new KeyValuePair<string, string>(DataFolder, DataFolderLabel),
                new KeyValuePair<string, string>(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "%LOCALAPPDATA%"),
                new KeyValuePair<string, string>(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%"),
            });
        }
        catch (Exception)
        {
            return ex.GetType().Name; // the folders couldn't be looked up: the message may hold a full path, so it's left out
        }
    }

    /// <summary>A file's bytes, read while others may have it open.</summary>
    public static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] bytes = new byte[stream.Length];
        int read = 0;
        while (read < bytes.Length)
        {
            int got = stream.Read(bytes, read, bytes.Length - read);
            if (got == 0)
            {
                break;
            }

            read += got;
        }

        return read == bytes.Length ? bytes : bytes[..read];
    }

    /// <summary>
    /// Writes <paramref name="bytes"/> to <paramref name="path"/> whole or not at all: a temporary file, then moved into
    /// place. Throws (IO errors) when it couldn't, leaving <paramref name="path"/> as it was and no temporary file behind.
    /// </summary>
    public static void WriteAtomically(string path, byte[] bytes)
    {
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        string temporary = path + PartSuffix;
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                ModLog.Warn($"Campaign files: couldn't remove {Path.GetFileName(temporary)} after a failed write ({ErrorText(cleanup)}).");
            }

            throw;
        }
    }

    /// <summary>
    /// Deletes <paramref name="path"/> and Easy Save's copies of it (<see cref="EasySaveCopies.Suffixes"/>) and the mod's
    /// own leftover. Returns how many went.
    /// </summary>
    public static int DeleteWithCopies(string path)
    {
        int deleted = 0;
        var files = new List<string> { path, path + PartSuffix };
        foreach (string suffix in EasySaveCopies.Suffixes)
        {
            files.Add(path + suffix);
        }

        foreach (string file in files)
        {
            if (File.Exists(file))
            {
                File.Delete(file);
                deleted++;
            }
        }

        return deleted;
    }

    private static bool IsInside(string fullPath, string folder)
    {
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static string FindDataFolder()
    {
        string local = string.Empty;
        try
        {
            local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
        catch (PlatformNotSupportedException)
        {
            // none on this platform
        }

        if (string.IsNullOrEmpty(local) || !Path.IsPathRooted(local))
        {
            ModLog.Warn("Campaign files: this PC has no local application data folder, so the co-op slots and backups stay in the game folder (UserData\\T2TOnline).");
            return ModFolder;
        }

        return Path.Combine(local, "T2T Online");
    }
}
#endif
