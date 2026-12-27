using QueensDomainVibes.Config;
using QueensDomainVibes.Core;
using Xunit;

namespace QueensDomainVibes.Tests;

public sealed class ConfigTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"qdv-test-{Guid.NewGuid():N}.json");
    private readonly List<string> _log = [];

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Defaults_SurviveSavingAndLoading()
    {
        ModConfig loaded = ModConfig.Parse(ModConfig.Default.ToJson());

        Assert.Equal(7398, loaded.Port);
        Assert.Equal(1, loaded.MasterScale);
        Assert.Equal(300, loaded.WorldFullStrengthDistance);
        Assert.Equal(1500, loaded.WorldSilentDistance);
        Assert.Equal(SignalCatalog.Defaults, loaded.Signals);
        Assert.Equal(23, loaded.Signals.Count);
    }

    [Fact]
    public void MissingValues_UseDefaults()
    {
        ModConfig config = ModConfig.Parse("""{ "signals": { "dash": { "strength": 10, } } } // comment""");

        Assert.Equal(SignalCatalog.Defaults["dash"] with { Strength = 10 }, config.Signals["dash"]);
        Assert.Equal(SignalCatalog.Defaults["swing"], config.Signals["swing"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ \"port\": 0 }")]
    [InlineData("{ \"masterScale\": -1 }")]
    [InlineData("{ \"masterscael\": 1 }")]
    [InlineData("{ \"worldSilentDistance\": 300 }")]
    [InlineData("{ \"signals\": { \"swnig\": {} } }")]
    [InlineData("{ \"signals\": { \"swing\": null } }")]
    [InlineData("{ \"signals\": { \"swing\": { \"strength\": 101 } } }")]
    [InlineData("{ \"signals\": { \"swing\": { \"seconds\": 0 } } }")]
    [InlineData("{ \"signals\": { \"swing\": { \"pattern\": \"buzz\" } } }")]
    [InlineData("{ \"signals\": { \"swing\": { \"cooldownMs\": -1 } } }")]
    [InlineData("{ \"signals\": { \"loop\": { \"seconds\": 1 } } }")]
    public void InvalidSettings_AreRefusedWithAReason(string json)
    {
        FormatException error = Assert.Throws<FormatException>(() => ModConfig.Parse(json));
        Assert.NotEmpty(error.Message);
    }

    [Fact]
    public void Watcher_CreatesAMissingFile()
    {
        var watcher = new ConfigFileWatcher(_path);

        Assert.Same(ModConfig.Default, watcher.Poll());
        Assert.Null(watcher.Poll());
        Assert.Equal(SignalCatalog.Defaults, ModConfig.Parse(File.ReadAllText(_path)).Signals);
    }

    [Fact]
    public void Watcher_LoadsEachSave_AndIgnoresAnInvalidOneWithOneLogLine()
    {
        var watcher = new ConfigFileWatcher(_path, _log.Add);
        Save("""{ "masterScale": 0.5 }""", 1);
        Assert.Equal(0.5, watcher.Poll()?.MasterScale);
        Assert.Null(watcher.Poll());
        _log.Clear();

        // Null means that the caller keeps the last good settings.
        Save("""{ "masterScale": oops }""", 2);
        Assert.Null(watcher.Poll());
        Assert.Null(watcher.Poll());
        Assert.Contains("not used", Assert.Single(_log));

        Save("""{ "masterScale": 0.7 }""", 3);
        Assert.Equal(0.7, watcher.Poll()?.MasterScale);

        File.Delete(_path);
        Assert.Null(watcher.Poll());
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public void Watcher_TriesAgainWhenTheFileIsLocked()
    {
        var watcher = new ConfigFileWatcher(_path, _log.Add);
        Save("""{ "masterScale": 0.5 }""", 1);
        using (new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(watcher.Poll());
        }

        Assert.Equal(0.5, watcher.Poll()?.MasterScale);
    }

    private void Save(string json, int version)
    {
        File.WriteAllText(_path, json);
        File.SetLastWriteTimeUtc(_path, new DateTime(2026, 1, 1, 0, 0, version, DateTimeKind.Utc));
    }
}
