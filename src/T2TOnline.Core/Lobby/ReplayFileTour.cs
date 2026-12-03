using System;
using System.Collections.Generic;
using System.Globalization;

namespace T2TOnline.Core.Lobby;

/// <summary>
/// The replay tour on a chosen recording (<c>replay file=&lt;name&gt;</c>): an earlier launch's recording (a five-player Quick Game
/// the host's relay recorded, say) loaded fresh by F2 as a friend's game would draw it, pictured mid-playback, with the
/// playback's HUD and player-marker lines read back. Its keys, plan, the name's check and the lines it reads; the plugin's
/// <c>LobbyUiCheck.ReplayFile.cs</c> runs it. Campaign recordings stay refused by F2 (a campaign match loads only for a friend
/// following a host's run).
/// </summary>
public static class ReplayFileTour
{
    /// <summary>The key naming the recording (<c>file=match-20261203T101530Z</c>, with or without its extension).</summary>
    public const string FileKey = "file";

    /// <summary>The key giving how many people the recording holds, for the markers' check (1 to 5; 5 by default).</summary>
    public const string PeopleKey = "people";

    /// <summary>The recordings' extension.</summary>
    public const string Extension = ".t2tstream";

    /// <summary>The people a recording is checked for when <see cref="PeopleKey"/> isn't given.</summary>
    public const int DefaultPeople = 5;

    /// <summary>The step.</summary>
    public const string FileStep = "rp_file";

    /// <summary>How long the playback is watched before its picture (real seconds).</summary>
    public const double PictureAfterSeconds = 12;

    /// <summary>The most a playback is watched before F2 stops it (real seconds).</summary>
    public const double MostPlaybackSeconds = 240;

    /// <summary>The playback's markers line's start (<c>PlayerProxies.End</c>).</summary>
    public const string MarkersStem = "Player markers: ";

    /// <summary>The playback's HUD line's start (<c>Hud.cs</c>, the channel's end line).</summary>
    public const string HudStem = "HUD channel: ";

    /// <summary>The keys the replay tour takes.</summary>
    public static IReadOnlyList<UiCheckKey> Keys { get; } = new[]
    {
        UiCheckKey.Token(FileKey, "a recording's file name in dev/streams or a tour's folder (newest first): F2 on it, a picture mid-playback, its HUD and player-marker lines (without it the tour runs as before)"),
        UiCheckKey.Number(PeopleKey, "with file=: how many people the recording holds, for the markers' check (5 by default)", 1, LobbyState.LobbySize),
    };

    /// <summary>The plan with <see cref="FileKey"/>: the chosen recording, then the tour's end.</summary>
    public static IReadOnlyList<UiCheckStep> Steps { get; } = new[]
    {
        new UiCheckStep(FileStep, "F2 on the chosen recording (refused: missing, unreadable, older protocol, a campaign's): its match loaded fresh and played as a friend's game draws it; a picture mid-playback; the HUD and player-marker lines read back, the markers for the recording's people", Needs: UiCheckNeeds.PlayersSettings),
        new UiCheckStep("finish", "Everything back; the files compared", UiCheckStepKind.Finish),
    };

    /// <summary>The replay tour's check of its keys together: <see cref="PeopleKey"/> only with <see cref="FileKey"/>, and the name a plain file's.</summary>
    public static string? KeysCheck(IReadOnlyList<KeyValuePair<string, string>> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string? file = null;
        bool people = false;
        foreach (KeyValuePair<string, string> argument in arguments)
        {
            file = argument.Key == FileKey ? argument.Value : file;
            people |= argument.Key == PeopleKey;
        }

        if (people && file == null)
        {
            return $"{PeopleKey}= needs {FileKey}=: it checks the chosen recording's markers";
        }

        return file == null ? null : NameProblem(file);
    }

    /// <summary>What's wrong with <paramref name="name"/> as a recording's file name, or null: a plain name (no dot first, no "..").</summary>
    public static string? NameProblem(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return $"{FileKey}= names no file";
        }

        if (name[0] == '.' || name.Contains("..", StringComparison.Ordinal))
        {
            return $"{FileKey}= takes a file's own name, not \"{(name.Length > 24 ? name[..24] + "..." : name)}\"";
        }

        foreach (char c in name)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '.' or '-'))
            {
                return $"{FileKey}= takes letters, digits, '_', '.' and '-'";
            }
        }

        return null;
    }

    /// <summary>The file's name for <paramref name="name"/>: with <see cref="Extension"/> added when it hasn't one.</summary>
    public static string FileName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name : name + Extension;
    }

    /// <summary>The people <paramref name="request"/> checks the markers for (<see cref="DefaultPeople"/> without the key).</summary>
    public static int PeopleIn(UiCheckRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Value(PeopleKey) is { } text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int people) ? Math.Clamp(people, 1, LobbyState.LobbySize) : DefaultPeople;
    }

    /// <summary>
    /// What's wrong with a recording made by protocol <paramref name="fileProtocol"/> for this build's <paramref name="buildProtocol"/>,
    /// or null: an older one's layout isn't this build's (a newer one neither).
    /// </summary>
    public static string? ProtocolProblem(int fileProtocol, int buildProtocol) => fileProtocol == buildProtocol ? null
        : string.Create(CultureInfo.InvariantCulture, $"the recording was made by protocol {fileProtocol}; this build plays protocol {buildProtocol} recordings: record it again with this release");

    /// <summary>
    /// Reads the playback's markers line: <c>Player markers: 6 of the host's players mirrored (game player 0, 1, 2, 3, 4, 5); ...</c>.
    /// False for any other line.
    /// </summary>
    public static bool TryReadMarkers(string? line, out int players)
    {
        players = 0;
        const string Mirrored = " of the host's players mirrored";
        int at = line?.IndexOf(MarkersStem, StringComparison.Ordinal) ?? -1;
        if (line == null || at < 0)
        {
            return false;
        }

        int start = at + MarkersStem.Length;
        int end = line.IndexOf(Mirrored, start, StringComparison.Ordinal);
        return end > start && end - start <= 3 && int.TryParse(line.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out players);
    }

    /// <summary>Reads the playback's HUD line: <c>HUD channel: 412 HUD messages applied ...</c>. False for any other line.</summary>
    public static bool TryReadHud(string? line, out int messages)
    {
        messages = 0;
        const string Applied = " HUD messages applied";
        int at = line?.IndexOf(HudStem, StringComparison.Ordinal) ?? -1;
        if (line == null || at < 0)
        {
            return false;
        }

        int start = at + HudStem.Length;
        int end = line.IndexOf(Applied, start, StringComparison.Ordinal);
        return end > start && end - start <= 9 && int.TryParse(line.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out messages);
    }

    /// <summary>
    /// What's wrong with the playback's lines, or null: a markers line mirroring at least <paramref name="people"/> of the host's
    /// players (the recording's people; the host's keyboard may be one more), and a HUD line with messages applied.
    /// </summary>
    public static string? LinesProblem(int? markers, int? hudMessages, int people)
    {
        if (markers is not { } mirrored)
        {
            return "no Player markers line after the playback: its players weren't mirrored";
        }

        if (mirrored < people)
        {
            return string.Create(CultureInfo.InvariantCulture, $"the playback mirrored {mirrored} of the host's players; the recording should hold {people} people");
        }

        return hudMessages is > 0 ? null : "no HUD message applied in the playback";
    }

    /// <summary>The plan's line at the tour's start: <c>replay: the plan has 2 steps, rp_file on match-...t2tstream (file=)</c>.</summary>
    public static string PlanLine(string fileName, int people) =>
        string.Create(CultureInfo.InvariantCulture, $"replay: the plan has {Steps.Count} steps, {FileStep} on {fileName} ({FileKey}=), its markers for {people} people");
}
