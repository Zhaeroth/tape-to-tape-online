using System;
using System.Globalization;
using T2TOnline.Core.Serialization;

namespace T2TOnline.Core.Protocol;

/// <summary>
/// Host to friend (channel 1, <see cref="MessageType.NoSkater"/>, protocol 10): the friend's game player has no skater in the
/// match in play, because their side has more people than skaters (D161). Layout: home skaters (u8), visitor skaters (u8),
/// each 1 to <see cref="MaxSkaters"/>: the match's count as its rules page labels it ("4v4").
/// </summary>
/// <param name="HomeSkaters">The match's skaters for the home team.</param>
/// <param name="VisitorSkaters">The match's skaters for the visiting team.</param>
public readonly record struct NoSkaterMessage(byte HomeSkaters, byte VisitorSkaters)
{
    /// <summary>The most skaters a team is said to have (the game's teams take at most 6 people a side).</summary>
    public const byte MaxSkaters = 6;

    /// <summary>The count as the game's rules page labels it, in the log's words: "4v4" (home, then visitor).</summary>
    public string Text => SkaterCountText.Of(HomeSkaters, VisitorSkaters);

    /// <summary>True when both counts are within 1 to <see cref="MaxSkaters"/>.</summary>
    public bool IsValid => HomeSkaters is >= 1 and <= MaxSkaters && VisitorSkaters is >= 1 and <= MaxSkaters;

    /// <summary>Writes the payload (after the header). Throws <see cref="ArgumentException"/> for counts out of range.</summary>
    public void Write(BitWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (!IsValid)
        {
            throw new ArgumentException($"skaters {HomeSkaters} and {VisitorSkaters} are out of range", nameof(writer));
        }

        writer.WriteByte(HomeSkaters);
        writer.WriteByte(VisitorSkaters);
    }

    /// <summary>Reads the payload. False for truncated data, a count out of range or bytes left over. Never throws.</summary>
    public static bool TryRead(ref BitReader reader, out NoSkaterMessage message)
    {
        byte home = reader.ReadByte();
        byte visitor = reader.ReadByte();
        message = default;
        var read = new NoSkaterMessage(home, visitor);
        if (reader.IsOverrun || reader.RemainingBits >= 8 || !read.IsValid)
        {
            return false;
        }

        message = read;
        return true;
    }
}

/// <summary>A match's skater count as the game's rules page labels it, in the log's words (the game's English term, "{0}v{1}").</summary>
public static class SkaterCountText
{
    /// <summary>"4v4": home, then visitor, in the invariant culture.</summary>
    public static string Of(int home, int visitor) => string.Create(CultureInfo.InvariantCulture, $"{home}v{visitor}");
}
