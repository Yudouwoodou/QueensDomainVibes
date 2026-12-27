using System.Globalization;
using QueensDomainVibes.Events;
using Xunit;

namespace QueensDomainVibes.Tests;

public sealed class EventLineParserTests
{
    // Lines in the form that events.lua and main.lua write them.
    public static TheoryData<string, GameEvent> ValidLines => new()
    {
        { "1\t1\tsession\t0.1.0", new SessionEvent(1, "0.1.0") },
        { "1\t2\talive\t0\t1", new AliveEvent(2, false, true) },
        { "1\t3\talive\t1\t0", new AliveEvent(3, true, false) },
        {
            "1\t42\trumble\tTookDamage_FF\t1.000\t0\tplayer\t0.0\t0",
            new RumbleEvent(42, "TookDamage_FF", 1, false, true, 0, 0)
        },
        {
            "1\t43\trumble\tPlatform_RumbleLoop_FF\t0.750\t1\tworld\t812.5\t7",
            new RumbleEvent(43, "Platform_RumbleLoop_FF", 0.75, true, false, 812.5, 7)
        },
        {
            "1\t44\trumble\tHugeImpact_FF\t1.000\t0\tworld\t999999.0\t0",
            new RumbleEvent(44, "HugeImpact_FF", 1, false, false, 999999, 0)
        },
        { "1\t45\tloop_end\t7", new LoopEndEvent(45, 7) },
        { "1\t46\tlow_health_beat", new LowHealthBeatEvent(46) },
        { "1\t47\tdied", new DiedEvent(47) },
        { "1\t48\trespawned\r", new RespawnedEvent(48) }
    };

    [Theory]
    [MemberData(nameof(ValidLines))]
    public void ReadsEveryEventType(string line, GameEvent expected)
    {
        Assert.True(EventLineParser.TryParse(line, out GameEvent? actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("1\t1")]
    [InlineData("2\t1\tdied")]
    [InlineData("1\tx\tdied")]
    [InlineData("1\t1\tsomething_new\t5")]
    [InlineData("1\t1\tdied\textra")]
    [InlineData("1\t1\talive\t0")]
    [InlineData("1\t1\talive\t0\t2")]
    [InlineData("1\t1\tloop_end\t-1")]
    [InlineData("1\t1\trumble\tLanded_FF\t1.000\t0\tplayer\t0.0")]
    [InlineData("1\t1\trumble\t\t1.000\t0\tplayer\t0.0\t0")]
    [InlineData("1\t1\trumble\tLanded_FF\t1,000\t0\tplayer\t0.0\t0")]
    [InlineData("1\t1\trumble\tLanded_FF\tinf\t0\tplayer\t0.0\t0")]
    [InlineData("1\t1\trumble\tLanded_FF\t-nan(ind)\t0\tplayer\t0.0\t0")]
    [InlineData("1\t1\trumble\tLanded_FF\t1.000\t0\tenemy\t0.0\t0")]
    [InlineData("1\t1\trumble\tLanded_FF\t1.000\t0\tworld\t-5.0\t0")]
    public void RejectsMalformedAndUnknownLines(string line)
    {
        Assert.False(EventLineParser.TryParse(line, out GameEvent? gameEvent));
        Assert.Null(gameEvent);
    }

    [Fact]
    public void ReadsNumbersTheSameWayInEveryCulture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        var commaCulture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        commaCulture.NumberFormat.NumberDecimalSeparator = ",";
        commaCulture.NumberFormat.NumberGroupSeparator = ".";
        CultureInfo.CurrentCulture = commaCulture;
        try
        {
            Assert.True(EventLineParser.TryParse("1\t1\trumble\tX\t1.250\t0\tworld\t812.5\t0", out GameEvent? gameEvent));
            var rumble = Assert.IsType<RumbleEvent>(gameEvent);
            Assert.Equal(1.25, rumble.Intensity);
            Assert.Equal(812.5, rumble.Distance);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
