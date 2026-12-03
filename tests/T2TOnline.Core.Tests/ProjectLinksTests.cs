using System;
using System.Linq;

namespace T2TOnline.Core.Tests;

public class ProjectLinksTests
{
    [Fact]
    public void The_short_forms_are_the_one_repository_and_its_tails()
    {
        Assert.EndsWith("/issues", ProjectLinks.IssuesShort, StringComparison.Ordinal);
        Assert.EndsWith("/releases", ProjectLinks.ReleasesShort, StringComparison.Ordinal);
        string repository = ProjectLinks.IssuesShort[..^"/issues".Length];
        Assert.Equal(repository, ProjectLinks.ReleasesShort[..^"/releases".Length]);
        Assert.False(repository.EndsWith('/'));
    }

    [Fact]
    public void The_short_forms_use_only_characters_every_language_draws()
    {
        // Letters, digits and . / - are in every font of every language (the checker proves it against the game's own fonts: lobbywords_check.py).
        foreach (string text in new[] { ProjectLinks.IssuesShort, ProjectLinks.ReleasesShort })
        {
            Assert.All(text, c => Assert.True(c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '.' or '/' or '-', $"'{c}' in {text}"));
            Assert.DoesNotContain("://", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_page_is_one_line_without_spaces()
    {
        foreach (string text in new[] { ProjectLinks.IssuesShort, ProjectLinks.ReleasesShort })
        {
            Assert.False(text.Any(char.IsWhiteSpace), text);
        }
    }
}
