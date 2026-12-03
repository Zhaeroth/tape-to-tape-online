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
