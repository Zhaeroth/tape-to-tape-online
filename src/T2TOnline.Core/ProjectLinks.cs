namespace T2TOnline.Core;

/// <summary>
/// Where the project lives online: the one place its address is written in code. Everything a player reads (a word, a prompt, a
/// notice) takes it from here as an argument, and nothing the mod writes to a log or a report holds it. Properties, not
/// constants: the compiler copies a constant into every assembly that reads it, and the address is to be in this assembly only.
/// </summary>
public static class ProjectLinks
{
    /// <summary>
    /// Where a problem is reported (the project's issues), as a player reads it on a screen: no scheme, so it fits a line and cannot be
    /// mistaken for something to click.
    /// Plain letters, digits and <c>.</c>, <c>/</c>, <c>-</c>: <c>tools/checks/lobbywords_check.py</c> proves every one is drawn by the game's fonts in
    /// all 15 languages.
    /// </summary>
    public static string IssuesShort => "github.com/Zhaeroth/tape-to-tape-online/issues";

    /// <summary>Where the releases are listed, as a player reads it on a screen (see <see cref="IssuesShort"/>).</summary>
    public static string ReleasesShort => "github.com/Zhaeroth/tape-to-tape-online/releases";
}
