using System;
using System.IO;
using System.Linq;
using System.Text;
using T2TOnline.Core.Diagnostics;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Diagnostics;

/// <summary>
/// The corner notices' language (D157), read from the game's settings file: every name, every way the file can be odd, and the file left as
/// it was. The files here are made up in the real file's layout (Easy Save's JSON, tab-indented, each value wrapped with its type).
/// </summary>
public sealed class NoticeLanguageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "t2t-notice-language-" + Guid.NewGuid().ToString("N"));

    public NoticeLanguageTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test's own temporary folder: nothing else to do.
        }
    }

    // The game's settings file as it writes it, with made-up values and the language given (null: no language key at all).
    private static string Config(string? language, string? languageValue = null)
    {
        var text = new StringBuilder();
        text.Append("{\n\t\"quality\" : {\n\t\t\"__type\" : \"int\",\n\t\t\"value\" : 2\n\t},\n");
        text.Append("\t\"width\" : {\n\t\t\"__type\" : \"int\",\n\t\t\"value\" : 1920\n\t},\n");
        text.Append("\t\"height\" : {\n\t\t\"__type\" : \"int\",\n\t\t\"value\" : 1080\n\t},\n");
        text.Append("\t\"fullScreenMode\" : {\n\t\t\"__type\" : \"UnityEngine.FullScreenMode,UnityEngine.CoreModule\",\n\t\t\"value\" : 1\n\t},\n");
        if (languageValue != null)
        {
            text.Append("\t\"language\" : ").Append(languageValue).Append(",\n");
        }
        else if (language != null)
        {
            text.Append("\t\"language\" : {\n\t\t\"__type\" : \"string\",\n\t\t\"value\" : \"").Append(language).Append("\"\n\t},\n");
        }

        text.Append("\t\"master\" : {\n\t\t\"__type\" : \"float\",\n\t\t\"value\" : 0.5\n\t},\n");
        text.Append("\t\"antiAliasingMode_v2\" : {\n\t\t\"__type\" : \"Settings.AntiAliasingMode,MainScriptsAssembly\",\n\t\t\"value\" : 3\n\t},\n");
        text.Append("\t\"volumeBaseline\" : {\n\t\t\"__type\" : \"bool\",\n\t\t\"value\" : true\n\t}\n}");
        return text.ToString();
    }

    private static NoticeLanguageRead Read(string text) => NoticeLanguage.FromConfigBytes(Encoding.UTF8.GetBytes(text));

    private string Write(string text) => Write(Encoding.UTF8.GetBytes(text));

    private string Write(byte[] bytes)
    {
        File.WriteAllBytes(Path.Combine(_folder, NoticeLanguage.ConfigFile), bytes);
        return Path.Combine(_folder, NoticeLanguage.ConfigFile);
    }

    [Theory]
    [InlineData("English", "en")]
    [InlineData("French", "fr")]
    [InlineData("German", "de")]
    [InlineData("Portuguese (Brazil)", "pt-BR")]
    [InlineData("Finnish", "fi")]
    [InlineData("Russian", "ru")]
    [InlineData("Swedish", "sv")]
    [InlineData("Chinese (Simplified)", "zh-CN")]
    [InlineData("Czech", "cs")]
    [InlineData("Ukrainian", "uk")]
    [InlineData("Romanian", "ro")]
    [InlineData("Japanese", "ja")]
    public void Each_language_the_game_shows_is_read_as_its_own(string name, string code)
    {
        NoticeLanguageRead read = Read(Config(name));
        Assert.True(read.FromConfig, read.Why);
        Assert.Equal(code, read.Code);
        Assert.Equal(name, LobbyWords.Languages[read.Language]);
        Assert.Equal($"Notice language: {code} (from the game's config).", read.LogLine);
    }

    [Theory]
    [InlineData("Spanish")]
    [InlineData("Italian")]
    [InlineData("Polish")]
    public void A_language_of_the_games_source_it_doesnt_offer_is_english_as_the_game_shows_it(string name)
    {
        NoticeLanguageRead read = Read(Config(name));
        Assert.Equal(0, read.Language);
        Assert.Equal($"the game shows English for {name}, which it doesn't offer", read.Why);
        Assert.Equal($"Notice language: en (English: the game shows English for {name}, which it doesn't offer).", read.LogLine);
    }

    [Fact]
    public void All_fifteen_names_are_read_one_way_or_the_other()
    {
        foreach (string name in LobbyWords.Languages)
        {
            NoticeLanguageRead read = Read(Config(name));
            Assert.Equal(NoticeLanguage.Offered.Contains(name) ? LobbyWords.Languages.ToList().IndexOf(name) : 0, read.Language);
        }
    }

    [Theory]
    [InlineData("french", "fr")]
    [InlineData("JAPANESE", "ja")]
    [InlineData("Chinese (Simplified)", "zh-CN")]
    [InlineData("German (Austria)", "de")]
    public void A_name_is_read_by_the_mods_one_rule(string name, string code)
    {
        Assert.Equal(code, Read(Config(name)).Code);
    }

    [Theory]
    [InlineData("Klingon", "the game's config names a language T2T Online doesn't know")]
    [InlineData("Chinese (Traditional)", "the game's config names a language T2T Online doesn't know")]
    [InlineData("Korean", "the game's config names a language T2T Online doesn't know")]
    [InlineData("", "the game's config names no language")]
    [InlineData("  ", "the game's config names no language")]
    public void An_unknown_or_blank_name_is_english_and_isnt_written_in_the_log(string name, string why)
    {
        NoticeLanguageRead read = Read(Config(name));
        Assert.Equal(0, read.Language);
        Assert.Equal(why, read.Why);
        Assert.DoesNotContain(name.Length > 2 ? name : "\u0001", read.LogLine, StringComparison.Ordinal);
    }

    [Fact]
    public void No_language_key_or_a_value_that_isnt_a_text_is_english()
    {
        Assert.Equal("the game's config names no language", Read(Config(null)).Why);
        Assert.Equal("the game's config names no language", Read(Config(null, "{ \"__type\" : \"int\", \"value\" : 3 }")).Why);
        Assert.Equal("the game's config names no language", Read(Config(null, "{ \"__type\" : \"string\" }")).Why);
        Assert.Equal("the game's config names no language", Read(Config(null, "null")).Why);
        Assert.Equal("the game's config names no language", Read("[\"language\", \"French\"]").Why);
        Assert.Equal("the game's config names no language", Read("{ \"other\" : { \"language\" : { \"value\" : \"French\" } } }").Why);
    }

    [Fact]
    public void A_bare_text_value_is_taken_too()
    {
        Assert.Equal("fr", Read(Config(null, "\"French\"")).Code);
    }

    [Fact]
    public void A_number_easy_save_writes_as_a_bare_word_elsewhere_doesnt_stop_the_read()
    {
        string text = Config("Czech").Replace("\"value\" : 0.5", "\"value\" : NaN", StringComparison.Ordinal);
        Assert.Contains("NaN", text, StringComparison.Ordinal);
        Assert.Equal("cs", Read(text).Code);
    }

    [Fact]
    public void A_byte_order_mark_is_read_past()
    {
        byte[] bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Config("Swedish"))).ToArray();
        Assert.Equal("sv", NoticeLanguage.FromConfigBytes(bytes).Code);
    }

    [Theory]
    [InlineData("", "the game's config is empty")]
    [InlineData(" \r\n\t ", "the game's config is empty")]
    [InlineData("not json at all", "the game's config isn't Easy Save's JSON")]
    [InlineData("{ \"language\" : { \"value\" : \"French\" ", "the game's config isn't Easy Save's JSON")]
    [InlineData("\u0089PNG\r\n", "the game's config isn't Easy Save's JSON")]
    public void An_empty_or_broken_file_is_english(string text, string why)
    {
        NoticeLanguageRead read = Read(text);
        Assert.Equal(0, read.Language);
        Assert.Equal(why, read.Why);
    }

    [Fact]
    public void Random_bytes_never_throw_and_read_as_english()
    {
        var random = new Random(157);
        for (int i = 0; i < 200; i++)
        {
            byte[] bytes = new byte[random.Next(0, 300)];
            random.NextBytes(bytes);
            NoticeLanguageRead read = NoticeLanguage.FromConfigBytes(bytes);
            Assert.Equal(0, read.Language);
            Assert.False(read.FromConfig);
        }
    }

    [Fact]
    public void Nesting_past_the_limit_is_english_not_a_crash()
    {
        string deep = new string('[', 5000) + new string(']', 5000);
        Assert.Equal("the game's config isn't Easy Save's JSON", Read(deep).Why);
    }

    [Fact]
    public void A_file_over_64_KiB_isnt_read()
    {
        Assert.Equal(64 * 1024, NoticeLanguage.MaxConfigBytes);
        string big = Config("French").Replace("\"quality\"", "\"padding\" : \"" + new string('x', NoticeLanguage.MaxConfigBytes) + "\",\n\t\"quality\"", StringComparison.Ordinal);
        Assert.Equal("the game's config is over 64 KiB", Read(big).Why);

        Write(big);
        NoticeLanguageRead read = NoticeLanguage.FromSaveFolder(_folder);
        Assert.Equal(0, read.Language);
        Assert.Equal("the game's config is over 64 KiB", read.Why);
    }

    [Fact]
    public void The_file_in_the_save_folder_is_read()
    {
        Write(Config("Ukrainian"));
        Assert.Equal("uk", NoticeLanguage.FromSaveFolder(_folder).Code);
    }

    [Fact]
    public void No_file_or_no_folder_is_english()
    {
        Assert.Equal("the game's config isn't there", NoticeLanguage.FromSaveFolder(_folder).Why);
        Assert.Equal("the game's config isn't there", NoticeLanguage.FromSaveFolder(Path.Combine(_folder, "missing")).Why);
        Assert.Equal("the save folder isn't known", NoticeLanguage.FromSaveFolder(null).Why);
        Assert.Equal("the save folder isn't known", NoticeLanguage.FromSaveFolder(string.Empty).Why);
        Assert.False(File.Exists(Path.Combine(_folder, NoticeLanguage.ConfigFile)), "the reader made the file");
    }

    [Fact]
    public void A_folder_name_with_characters_a_path_cant_have_never_throws()
    {
        NoticeLanguageRead read = NoticeLanguage.FromSaveFolder("bad\0folder");
        Assert.Equal(0, read.Language);
        Assert.StartsWith("the game's config", read.Why, StringComparison.Ordinal);
        Assert.DoesNotContain("bad", read.LogLine, StringComparison.Ordinal);
    }

    [Fact]
    public void The_file_is_never_changed()
    {
        string path = Write(Config("Romanian"));
        byte[] before = File.ReadAllBytes(path);
        DateTime written = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, written);

        Assert.Equal("ro", NoticeLanguage.FromSaveFolder(_folder).Code);

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        Assert.Equal(new[] { NoticeLanguage.ConfigFile }, Directory.GetFiles(_folder).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void A_writer_that_shares_the_file_doesnt_stop_the_read_and_the_read_doesnt_stop_it()
    {
        string path = Write(Config("Finnish"));

        // A writer holding the file open (sharing reading), as a program that saves in place would.
        using (var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.Equal("fi", NoticeLanguage.FromSaveFolder(_folder).Code);
            writer.WriteByte((byte)' ');
        }

        // The reader holds nothing after it: the file can be opened alone, replaced and deleted.
        NoticeLanguage.FromSaveFolder(_folder);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
        }

        File.Move(path, path + ".old");
        File.Delete(path + ".old");
    }

    [Fact]
    public void A_file_another_program_holds_alone_is_english_and_never_throws()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // only Windows enforces a share mode, and the game runs there
        }

        Write(Config("French"));
        using (new FileStream(Path.Combine(_folder, NoticeLanguage.ConfigFile), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            NoticeLanguageRead read = NoticeLanguage.FromSaveFolder(_folder);
            Assert.Equal(0, read.Language);
            Assert.Equal("the game's config couldn't be read (IOException)", read.Why);
            Assert.Equal("Notice language: en (English: the game's config couldn't be read (IOException)).", read.LogLine);
        }
    }

    [Fact]
    public void A_folder_named_like_the_file_is_english()
    {
        Directory.CreateDirectory(Path.Combine(_folder, NoticeLanguage.ConfigFile));
        Assert.Equal("the game's config isn't there", NoticeLanguage.FromSaveFolder(_folder).Why);
    }

    [Fact]
    public void The_codes_are_the_words_languages_in_their_order()
    {
        Assert.Equal(LobbyWords.LanguageCount, NoticeLanguage.Codes.Count);
        Assert.Equal(new[] { "en", "fr", "es", "de", "it", "pt-BR", "fi", "ru", "sv", "zh-CN", "cs", "uk", "pl", "ro", "ja" }, NoticeLanguage.Codes);
        Assert.Equal("en", NoticeLanguage.Code(-1));
        Assert.Equal("en", NoticeLanguage.Code(99));
        Assert.Equal("ja", NoticeLanguage.Code(14));
    }

    [Fact]
    public void The_offered_names_are_twelve_of_the_words_languages_and_english_instead_starts_empty()
    {
        Assert.Equal(12, NoticeLanguage.Offered.Count);
        Assert.All(NoticeLanguage.Offered, name => Assert.Contains(name, LobbyWords.Languages));
        Assert.Equal(new[] { "Spanish", "Italian", "Polish" }, LobbyWords.Languages.Except(NoticeLanguage.Offered).ToArray());
        Assert.Empty(NoticeLanguage.EnglishInstead);
        Assert.All(NoticeLanguage.EnglishInstead, name => Assert.Contains(name, NoticeLanguage.Offered));
    }
}
