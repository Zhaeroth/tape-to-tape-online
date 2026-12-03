#if HAS_INTEROP
using System;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.NativeLobby;

namespace T2TOnline.Plugin.Runtime;

/// <summary>
/// The language the corner notices are drawn in (D157): the game's, read from its settings file the first time a notice needs it
/// (<see cref="NoticeLanguage"/>: read-only and shared, never written; no game call, so it holds on a game build the mod wasn't made for, D12),
/// and logged once. A check tour may set another for the drawing alone (<see cref="SetForTour"/>), which holds only while the tour does
/// (<see cref="TourHolds.On"/>): a tour that stops leaves nothing behind, and no file of the player's changes. Only ever asked from the
/// frame's update and GUI, long after MelonLoader's generator runs (D108). Game thread only. Never throws.
/// </summary>
internal static class CornerLanguage
{
    private static int _read = -1;
    private static int _tour = -1;

    /// <summary>A place in the words' languages: a check tour's while one holds and set one, else the game's (read now if it wasn't yet).</summary>
    public static int Current => _tour >= 0 && TourHolds.On ? _tour : _read >= 0 ? _read : Read();

    /// <summary>A check tour's language for the drawing (developer tools only; a place it doesn't know is English).</summary>
    public static void SetForTour(int language) => _tour = Math.Max(0, language);

    /// <summary>The tour is done with it: the game's language again.</summary>
    public static void EndTour() => _tour = -1;

    // Once: where the game keeps its settings, the file's language, one log line. Any failure is English (the reader never throws; the
    // engine's save folder is asked inside the guard).
    private static int Read()
    {
        NoticeLanguageRead read;
        try
        {
            read = NoticeLanguage.FromSaveFolder(UnityEngine.Application.persistentDataPath);
        }
        catch (Exception ex)
        {
            read = new NoticeLanguageRead(0, $"the save folder isn't known ({ex.GetType().Name})");
        }

        _read = read.Language;
        ModLog.Info(read.LogLine);
        return _read;
    }
}
#endif
