using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using T2TOnline.Core.Diagnostics;

namespace T2TOnline.Core.Tests.Diagnostics;

public class PatchOwnersTests
{
    // MelonLoader names a plugin's own instance "<assembly full name>:<mod name>".
    private const string PluginId = "T2TOnline, Version=0.13.0.0, Culture=neutral, PublicKeyToken=null:T2T Online";

    // A Harmony instance made in the plugin's code, and the literal or constant it is named by.
    private static readonly Regex NewInstance = new(@"new\s+(?:HarmonyLib\.)?Harmony\(\s*(?:""(?<id>[^""]*)""|(?<name>\w+))\s*\)", RegexOptions.CultureInvariant);

    // Any constructor call of Harmony's, read or not by the pattern above, and a name declared as a Harmony (a field or a
    // local): a target-typed new given to it makes an instance the pattern can't see.
    private static readonly Regex AnyConstructor = new(@"new\s+(?:HarmonyLib\.)?Harmony\s*\(", RegexOptions.CultureInvariant);
    private static readonly Regex HarmonyName = new(@"\b(?:HarmonyLib\.)?Harmony\??\s+(?<name>\w+)\s*(?:;|=|\?\?=)", RegexOptions.CultureInvariant);

    [Theory]
    [InlineData("t2tonline.clientmode")]
    [InlineData("t2tonline.saveguard")]
    [InlineData("t2tonline.players")]
    [InlineData("t2tonline.teamseats")]
    [InlineData("T2TOnline.Housekeeping")]
    [InlineData(PluginId)]
    public void The_mods_instances_are_the_mods(string owner) => Assert.True(PatchOwners.IsMods(owner, PluginId));

    [Theory]
    [InlineData("com.example.othermod")]
    [InlineData("MelonLoader")]
    [InlineData("t2tonline")]
    [InlineData("T2TOnline, Version=0.12.2.0, Culture=neutral, PublicKeyToken=null:T2T Online")]
    [InlineData("xt2tonline.players")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_owners_are_not(string? owner) => Assert.False(PatchOwners.IsMods(owner, PluginId));

    [Fact]
    public void A_method_is_the_mods_when_any_of_its_owners_is()
    {
        Assert.True(PatchOwners.AnyIsMods(new[] { "com.example.othermod", "t2tonline.saveguard" }, PluginId));
        Assert.True(PatchOwners.AnyIsMods(new[] { PluginId }, PluginId));
        Assert.False(PatchOwners.AnyIsMods(new[] { "com.example.othermod", "MelonLoader" }, PluginId));
        Assert.False(PatchOwners.AnyIsMods(Array.Empty<string>(), PluginId));
        Assert.False(PatchOwners.AnyIsMods(null, PluginId));
    }

    // The audit reads the instances by their ids: one named otherwise would patch unaudited.
    [Fact]
    public void Every_harmony_instance_in_the_plugin_is_named_for_the_audit()
    {
        var ids = new List<string>();
        foreach (string file in Directory.EnumerateFiles(PluginFolder(), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            Assert.Empty(Unreadable(text).Select(what => $"{Path.GetFileName(file)} makes a Harmony instance whose id this test can't read: {what}"));
            foreach (Match match in NewInstance.Matches(text))
            {
                string id = match.Groups["id"].Success ? match.Groups["id"].Value : ConstantIn(text, match.Groups["name"].Value, file);
                Assert.True(PatchOwners.IsMods(id, PluginId), $"{Path.GetFileName(file)} makes a Harmony instance the patch audit doesn't read: \"{id}\"");
                ids.Add(id);
            }
        }

        Assert.Superset(
            new HashSet<string>(StringComparer.Ordinal) { "t2tonline.clientmode", "t2tonline.saveguard", "t2tonline.players", "t2tonline.teamseats", "T2TOnline.Housekeeping" },
            ids.ToHashSet(StringComparer.Ordinal));
    }

    // The source scan itself: an instance made any other way than a constructor call with a literal or a constant id fails it.
    [Theory]
    [InlineData("_harmony ??= new HarmonyLib.Harmony(\"t2tonline.example\");", 0)]
    [InlineData("var harmony = new Harmony(HarmonyId);", 0)]
    [InlineData("private static void Install(HarmonyLib.Harmony harmony, List<string> failed) { }", 0)]
    [InlineData("List<MethodBase> patched = HarmonyLib.Harmony.GetAllPatchedMethods().ToList();", 0)]
    [InlineData("private static HarmonyLib.Harmony? _harmony;\n_harmony ??= new(\"t2tonline.example\");", 1)]
    [InlineData("private static readonly HarmonyLib.Harmony Patcher = new(\"t2tonline.example\");", 1)]
    [InlineData("var harmony = new HarmonyLib.Harmony(id: \"t2tonline.example\");", 1)]
    [InlineData("var harmony = new HarmonyLib.Harmony($\"t2tonline.{part}\");", 1)]
    [InlineData("HarmonyLib.Harmony.CreateAndPatchAll(typeof(Example));", 1)]
    public void An_instance_made_in_a_way_the_scan_cant_read_is_found(string code, int unreadable) => Assert.Equal(unreadable, Unreadable(code).Count);

    // What in a file makes a Harmony instance whose id NewInstance can't read.
    private static List<string> Unreadable(string text)
    {
        var found = new List<string>();
        int made = CountOf(AnyConstructor, text);
        int read = CountOf(NewInstance, text);
        if (made > read)
        {
            found.Add($"{made - read} constructor call(s) whose id isn't a literal or a constant");
        }

        foreach (Match declared in HarmonyName.Matches(text))
        {
            string name = declared.Groups["name"].Value;
            if (Regex.IsMatch(text, @"\b" + Regex.Escape(name) + @"\s*(?:\?\?)?=\s*new\s*\(", RegexOptions.CultureInvariant))
            {
                found.Add($"a target-typed new given to {name}");
            }
        }

        found.AddRange(Enumerable.Repeat("Harmony.CreateAndPatchAll (an id of Harmony's making)", CountOf(new Regex(@"\bCreateAndPatchAll\s*\(", RegexOptions.CultureInvariant), text)));
        return found;
    }

    // Regex.Count is newer than .NET 6, which these tests also run on.
    private static int CountOf(Regex regex, string text)
    {
        int count = 0;
        for (Match match = regex.Match(text); match.Success; match = match.NextMatch())
        {
            count++;
        }

        return count;
    }

    private static string ConstantIn(string text, string name, string file)
    {
        Match constant = Regex.Match(text, @"const\s+string\s+" + Regex.Escape(name) + @"\s*=\s*""(?<id>[^""]*)""", RegexOptions.CultureInvariant);
        Assert.True(constant.Success, $"{Path.GetFileName(file)} names a Harmony instance by {name}, which isn't a string constant of the file");
        return constant.Groups["id"].Value;
    }

    private static string PluginFolder()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "T2TOnline.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "T2TOnline.Plugin");
    }
}
