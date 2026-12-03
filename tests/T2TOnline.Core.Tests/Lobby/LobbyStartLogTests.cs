using System.Globalization;
using System.Threading;
using T2TOnline.Core.Lobby;

namespace T2TOnline.Core.Tests.Lobby;

/// <summary>The host's lines for a Start someone holds (D153): the answered question by counts, then the wait's lines.</summary>
public class LobbyStartLogTests
{
    [Fact]
    public void The_answered_question_says_both_counts_and_the_answer()
    {
        Assert.Equal("Lobby: Start asked with 1 not ready (0 not here): Wait.", LobbyStartLog.Asked(1, 0, startAnyway: false));
        Assert.Equal("Lobby: Start asked with 2 not ready (1 not here): Start anyway.", LobbyStartLog.Asked(2, 1, startAnyway: true));
        Assert.Equal("Lobby: Start asked with 0 not ready (0 not here): Start anyway.", LobbyStartLog.Asked(-1, -3, startAnyway: true));
    }

    [Fact]
    public void Someone_not_here_keeps_the_lines_the_lobby_always_wrote()
    {
        Assert.Equal(LobbyMeter.StartWaits("P#a1b2c3"), LobbyStartLog.Waits("P#a1b2c3", notHere: true));
        Assert.Equal(LobbyMeter.StartedWithout("P#a1b2c3", 4_200_000, wentOnAnyway: false), LobbyStartLog.StartedWithout("P#a1b2c3", notHere: true, 4_200_000, wentOnAnyway: false));
        Assert.Equal(LobbyMeter.StartedWithout("P#a1b2c3", 0, wentOnAnyway: true), LobbyStartLog.StartedWithout("P#a1b2c3", notHere: true, 0, wentOnAnyway: true));
    }

    [Fact]
    public void A_friend_not_ready_is_said_in_those_words()
    {
        Assert.Equal("Lobby: start waits: P#a1b2c3 isn't ready yet; it goes by itself when everyone is here and ready.", LobbyStartLog.Waits("P#a1b2c3", notHere: false));
        Assert.Equal("Lobby: start: P#a1b2c3 not ready, waited 4 s.", LobbyStartLog.StartedWithout("P#a1b2c3", notHere: false, 4_200_000, wentOnAnyway: false));
        Assert.Equal("Lobby: start: P#a1b2c3 not ready, started anyway.", LobbyStartLog.StartedWithout("P#a1b2c3", notHere: false, 0, wentOnAnyway: true));
    }

    [Fact]
    public void Nothing_passed_can_forge_a_line()
    {
        Assert.Equal("Lobby: start waits: a?b isn't ready yet; it goes by itself when everyone is here and ready.", LobbyStartLog.Waits("a\nb", notHere: false));
        Assert.Equal("Lobby: start: a?b not ready, started anyway.", LobbyStartLog.StartedWithout("a\nb", notHere: false, 0, wentOnAnyway: true));
    }

    [Fact]
    public void The_lines_read_the_same_in_every_culture()
    {
        CultureInfo before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("ar-SA");
            Assert.Equal("Lobby: Start asked with 12 not ready (3 not here): Wait.", LobbyStartLog.Asked(12, 3, startAnyway: false));
            Assert.Equal("Lobby: start: P#a1b2c3 not ready, waited 12 s.", LobbyStartLog.StartedWithout("P#a1b2c3", notHere: false, 12_000_000, wentOnAnyway: false));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }
}
