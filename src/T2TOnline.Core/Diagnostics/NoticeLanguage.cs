using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using T2TOnline.Core.Campaign;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Diagnostics;

/// <summary>What <see cref="NoticeLanguage"/> found: the language the corner notices are drawn in, and why it's English when it isn't the game's.</summary>
/// <param name="Language">A place in <see cref="LobbyWords.Languages"/>.</param>
/// <param name="Why">Empty when the language is the game's config's; else why the notices are in English (no path, no player text).</param>
public sealed record NoticeLanguageRead(int Language, string Why)
{
    /// <summary>True when the language is the one the game's config names.</summary>
    public bool FromConfig => Why.Length == 0;

    /// <summary>The language's code ("en", "pt-BR", "zh-CN").</summary>
    public string Code => NoticeLanguage.Code(Language);

    /// <summary>The log's line: <c>Notice language: fr (from the game's config).</c> or <c>Notice language: en (English: &lt;why&gt;).</c></summary>
    public string LogLine => FromConfig ? $"Notice language: {Code} (from the game's config)." : $"Notice language: {Code} (English: {Why}).";
}

/// <summary>
/// The language the corner notices speak (D157): the one the game shows, read without a game call, since on a game build the mod wasn't made
/// for it stays off the game's code (D12). The game keeps its language's name in its settings file, <c>config.es3</c> in its save folder
/// (Easy Save JSON: <c>"language": { "__type": "string", "value": "French" }</c>, written by <c>Settings.SystemSettings.Save</c>), and at
/// start-up shows it only when it is one it offers (<c>SystemSettings.AvailableLanguages</c>; any other name it shows as English). The file is
/// opened read-only, shared for reading, writing and deleting (the game may save it at start-up, and its write must never fail because of
/// the mod), read whole up to <see cref="MaxConfigBytes"/>, closed at once, and never written, made or moved. Anything unexpected (no file,
/// a file it can't read, too big, not JSON, no language, a name it doesn't know) means English, with why. Never throws.
/// </summary>
public static class NoticeLanguage
{
    /// <summary>The game's settings file, in its save folder.</summary>
    public const string ConfigFile = "config.es3";

    /// <summary>The key of the language's name in it.</summary>
    public const string LanguageKey = "language";

    /// <summary>The largest settings file read (the game's own is under 2 KiB).</summary>
    public const int MaxConfigBytes = 64 * 1024;

    // Why, for a file over MaxConfigBytes (a literal: the log line reads the same on every PC).
    private const string TooBig = "the game's config is over 64 KiB";

    /// <summary>The languages' codes, in <see cref="LobbyWords.Languages"/>' order (the game's own, as its Settings menu's language terms name them).</summary>
    public static IReadOnlyList<string> Codes { get; } = new[] { "en", "fr", "es", "de", "it", "pt-BR", "fi", "ru", "sv", "zh-CN", "cs", "uk", "pl", "ro", "ja" };

    /// <summary>
    /// The names the game shows at start-up (<c>Settings.SystemSettings.AvailableLanguages</c>, the Nov 6 build): its source has Spanish,
    /// Italian and Polish too, but at start-up it shows English for them, and so does the notice.
    /// </summary>
    public static IReadOnlyList<string> Offered { get; } = new[]
    {
        "English", "French", "German", "Czech", "Portuguese (Brazil)", "Russian", "Japanese", "Chinese (Simplified)", "Ukrainian", "Romanian", "Finnish", "Swedish",
    };

    /// <summary>
    /// Languages the corner's font can't draw, which show English instead. The corner is drawn by Unity's immediate-mode GUI, whose default
    /// font names the system's Arial: it has every letter of the Latin and Cyrillic languages, and Chinese and Japanese rest on Unity's fallback
    /// to the system's other fonts, which only a picture shows (the offline tour's <c>languages=on</c>). A language whose picture shows boxes
    /// goes here by its name (<c>"Japanese"</c>).
    /// </summary>
    public static IReadOnlyList<string> EnglishInstead { get; } = Array.Empty<string>();

    /// <summary>The code of <paramref name="language"/> (English for a place it doesn't know).</summary>
    public static string Code(int language) => (uint)language < (uint)Codes.Count ? Codes[language] : Codes[0];

    /// <summary>The language for the game's settings file in <paramref name="saveFolder"/> (the game's save folder). Never throws.</summary>
    public static NoticeLanguageRead FromSaveFolder(string? saveFolder)
    {
        try
        {
            if (string.IsNullOrEmpty(saveFolder))
            {
                return English("the save folder isn't known");
            }

            return FromFile(Path.Combine(saveFolder, ConfigFile));
        }
        catch (Exception ex)
        {
            return English($"the game's config couldn't be read ({ex.GetType().Name})");
        }
    }

    /// <summary>The language for the settings file at <paramref name="path"/>, opened read-only and shared. Never throws.</summary>
    public static NoticeLanguageRead FromFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return English("the game's config isn't there");
            }

            byte[]? bytes = ReadShared(path);
            return bytes == null ? English(TooBig) : FromConfigBytes(bytes);
        }
        catch (Exception ex)
        {
            return English($"the game's config couldn't be read ({ex.GetType().Name})");
        }
    }

    /// <summary>
    /// The language a settings file's bytes name: Easy Save's JSON, its top-level <see cref="LanguageKey"/> (the value Easy Save wraps, or a
    /// bare text). A file that is JSON but for the numbers Easy Save writes as bare words (a float that isn't finite) is read with those taken
    /// as nothing, as the run files are (<see cref="EasySaveNumbers"/>). Never throws.
    /// </summary>
    public static NoticeLanguageRead FromConfigBytes(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> json = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? bytes[3..] : bytes;
        if (IsBlank(json))
        {
            return English("the game's config is empty");
        }

        if (json.Length > MaxConfigBytes)
        {
            return English(TooBig);
        }

        if (TryName(json, out string? name, out bool notJson))
        {
            return FromName(name);
        }

        if (notJson && EasySaveNumbers.WithoutNonFinite(json) is { } finite && TryName(finite, out name, out _))
        {
            return FromName(name);
        }

        return English(notJson ? "the game's config isn't Easy Save's JSON" : "the game's config names no language");
    }

    /// <summary>
    /// The language <paramref name="name"/> names, by the mod's one rule (<see cref="GameLanguages.IndexOf"/>), then the game's: one it doesn't
    /// offer (<see cref="Offered"/>) is English, and so is one in <see cref="EnglishInstead"/>.
    /// </summary>
    public static NoticeLanguageRead FromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return English("the game's config names no language");
        }

        int language = GameLanguages.IndexOf(name);
        if (language < 0)
        {
            return English("the game's config names a language T2T Online doesn't know");
        }

        string game = LobbyWords.Languages[language];
        if (!Contains(Offered, game))
        {
            return English($"the game shows English for {game}, which it doesn't offer");
        }

        if (Contains(EnglishInstead, game))
        {
            return English($"the corner notice's font can't draw {game}");
        }

        return new NoticeLanguageRead(language, string.Empty);
    }

    private static NoticeLanguageRead English(string why) => new(0, why);

    private static bool Contains(IReadOnlyList<string> names, string name)
    {
        foreach (string each in names)
        {
            if (string.Equals(each, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsBlank(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or 0))
            {
                return false;
            }
        }

        return true;
    }

    // Read-only, shared with any writer or deleter, unbuffered: the whole file up to one byte past the limit (null: over it).
    private static byte[]? ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1);
        if (stream.Length > MaxConfigBytes)
        {
            return null;
        }

        byte[] buffer = new byte[(int)stream.Length + 1];
        int read = 0;
        while (read < buffer.Length)
        {
            int got = stream.Read(buffer, read, buffer.Length - read);
            if (got == 0)
            {
                break;
            }

            read += got;
        }

        // A file that grew past its length while it was read (the game writing it) is read again only on the next launch.
        return read > MaxConfigBytes ? null : buffer[..read];
    }

    // The top-level language's name in json; notJson: it didn't parse at all.
    private static bool TryName(ReadOnlySpan<byte> json, out string? name, out bool notJson)
    {
        name = null;
        notJson = false;
        try
        {
            var reader = new Utf8JsonReader(json, new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 64 });
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty(LanguageKey, out JsonElement language))
            {
                return false;
            }

            // Easy Save wraps each value with its type; a bare text is taken too.
            if (language.ValueKind == JsonValueKind.Object && language.TryGetProperty("value", out JsonElement value))
            {
                language = value;
            }

            if (language.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            name = language.GetString();
            return name != null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            notJson = ex is JsonException;
            return false;
        }
    }
}
