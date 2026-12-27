using System.Text.Json;
using QueensDomainVibes.Transport;
using Xunit;

namespace QueensDomainVibes.Tests;

public sealed class CowTipperProtocolTests
{
    [Fact]
    public void Hello_NamesTheMod()
    {
        Assert.Equal("""{"type":"hello","mod":"queens-domain-vibe","version":"0.1.0"}""",
            CowTipperProtocol.BuildHello("0.1.0"));
    }

    [Fact]
    public void Stop_HasOnlyItsType() => Assert.Equal("""{"type":"stop"}""", CowTipperProtocol.BuildStop());

    [Theory]
    [InlineData(-20, 0.0, "wave", -5, 1, 0.1, "wave", 0)]
    [InlineData(75, 1.25, "steady", 80, 75, 1.25, "steady", 80)]
    [InlineData(150, 99.0, "unknown", 150, 100, 60.0, "steady", 100)]
    [InlineData(50, double.NaN, "pulse", 50, 50, 0.1, "pulse", 50)]
    public void Effect_IsLimitedToTheAllowedRanges(
        int strength, double seconds, string pattern, int intensity,
        int expectedStrength, double expectedSeconds, string expectedPattern, int expectedIntensity)
    {
        JsonElement message = Parse(CowTipperProtocol.BuildEffect(strength, seconds, pattern, intensity));

        Assert.Equal("effect", message.GetProperty("type").GetString());
        Assert.Equal(expectedStrength, message.GetProperty("strength").GetInt32());
        Assert.Equal(expectedSeconds, message.GetProperty("seconds").GetDouble());
        Assert.Equal(expectedPattern, message.GetProperty("pattern").GetString());
        Assert.Equal(expectedIntensity, message.GetProperty("intensity").GetInt32());
    }

    [Theory]
    [InlineData(-5, 120, 20, 0, 100, 100)]
    [InlineData(140, -10, 9000, 100, 0, 5000)]
    [InlineData(25, 25, 1500, 25, 25, 1500)]
    public void Levels_AreLimitedToTheAllowedRanges(
        int level, int intensity, int ttl, int expectedLevel, int expectedIntensity, int expectedTtl)
    {
        JsonElement message = Parse(CowTipperProtocol.BuildLevels(level, intensity, new string('x', 90), ttl));

        Assert.Equal("levels", message.GetProperty("type").GetString());
        Assert.Equal(expectedLevel, message.GetProperty("all").GetInt32());
        Assert.Equal(expectedIntensity, message.GetProperty("intensity").GetInt32());
        Assert.Equal(expectedTtl, message.GetProperty("ttl").GetInt32());
        Assert.Equal(64, message.GetProperty("action").GetString()!.Length);
    }

    [Fact]
    public void ServerFrames_AreRead_AndBadOnesAreIgnored()
    {
        Assert.Equal(new CowTipperServerFrame("welcome", 1, 1, null), CowTipperProtocol.ParseServerFrame(
            """{"type":"welcome","apiVersion":1,"toys":[{"id":2,"name":"Test toy","motors":["vibrate"]}]}"""));
        Assert.Equal(new CowTipperServerFrame("error", null, null, "too fast"),
            CowTipperProtocol.ParseServerFrame("""{"type":"error","message":"too fast"}"""));
        Assert.Null(CowTipperProtocol.ParseServerFrame("not json"));
        Assert.Null(CowTipperProtocol.ParseServerFrame("[1]"));
        Assert.Null(CowTipperProtocol.ParseServerFrame("""{"type":5}"""));
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
}
