using System.Text;
using QueensDomainVibes.Events;
using Xunit;

namespace QueensDomainVibes.Tests;

public sealed class EventFileReaderTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"qdv-test-{Guid.NewGuid():N}.tsv");
    private FileStream? _game;

    public void Dispose()
    {
        _game?.Dispose();
        File.Delete(_path);
    }

    [Fact]
    public void MissingFile_IsWaitedFor_AndThenReadFromItsStart()
    {
        using var reader = new EventFileReader(_path);
        Assert.Empty(reader.Poll());

        StartGame();
        Write("1\t1\tsession\t0.1.0\n1\t2\tdied\n");

        Assert.Equal([new SessionEvent(1, "0.1.0"), new DiedEvent(2)], reader.Poll());
        Assert.Empty(reader.Poll());
    }

    [Fact]
    public void ExistingFile_IsJoinedAtItsEnd_WithoutReplayingOldEvents()
    {
        StartGame();
        Write("1\t1\tsession\t0.1.0\n1\t2\tdied\n");
        using var reader = new EventFileReader(_path);

        Assert.Empty(reader.Poll());
        Write("1\t3\talive\t0\t1\n");

        // No stand-in session event either: joining late is not a restart.
        Assert.Equal([new AliveEvent(3, false, true)], reader.Poll());
    }

    [Fact]
    public void JoiningInTheMiddleOfALine_SkipsTheRestOfThatLine()
    {
        StartGame();
        Write("1\t1\tsession\t0.1.0\n1\t");
        using var reader = new EventFileReader(_path);
        Assert.Empty(reader.Poll());

        // Without the skip, the rest would read as a valid line of its own.
        Write("1\t2\tdied\n1\t3\trespawned\n");

        Assert.Equal([new RespawnedEvent(3)], reader.Poll());
    }

    [Fact]
    public void HalfWrittenLine_IsReadOnceItIsComplete()
    {
        StartGame();
        using var reader = new EventFileReader(_path);
        reader.Poll();

        Write("1\t1\tdied\n1\t2\tresp");
        Assert.Equal([new DiedEvent(1)], reader.Poll());
        Assert.Empty(reader.Poll());

        Write("awned\n");
        Assert.Equal([new RespawnedEvent(2)], reader.Poll());
    }

    [Fact]
    public void EmptiedFile_IsReadFromItsStart()
    {
        StartGame();
        Write("1\t1\tsession\t0.1.0\n1\t2\talive\t0\t1\n1\t3\talive\t0\t1\n");
        using var reader = new EventFileReader(_path);
        reader.Poll();

        // The reader still has the file open while the game empties it, as when the game restarts.
        StartGame();
        Assert.Empty(reader.Poll());
        Write("1\t1\tsession\t0.1.0\n");

        Assert.Equal([new SessionEvent(1, "0.1.0")], reader.Poll());
    }

    [Theory]
    [InlineData(1)] // The new file is longer than the old position.
    [InlineData(0)] // It is exactly as long, and grows afterwards.
    public void EmptiedFileThatHasAlreadyGrownPastTheOldPosition_IsReadFromItsStart(int linesBeforePoll)
    {
        const string oldSession = "1\t1\tsession\t0.1.0\n1\t2\talive\t0\t1\n";
        const string newSession = "1\t1\tsession\t0.1.0\n1\t2\talive\t1\t1\n";
        StartGame();
        Write(oldSession);
        using var reader = new EventFileReader(_path);
        reader.Poll();

        StartGame();
        Write(newSession);
        if (linesBeforePoll == 0)
        {
            Assert.Empty(reader.Poll());
        }

        Write("1\t3\tdied\n");

        Assert.Equal([new SessionEvent(1, "0.1.0"), new AliveEvent(2, true, true), new DiedEvent(3)], reader.Poll());
    }

    [Fact]
    public void SequenceNumbersThatStartAgain_CountAsANewSession()
    {
        StartGame();
        using var reader = new EventFileReader(_path);
        reader.Poll();

        Write("1\t8\talive\t0\t1\n1\t1\talive\t1\t1\n1\t2\tdied\n");

        Assert.Equal(
            [new AliveEvent(8, false, true), new SessionEvent(1, "unknown"), new AliveEvent(1, true, true), new DiedEvent(2)],
            reader.Poll());
    }

    [Fact]
    public void MalformedLines_AreSkipped_AndReportedOnce()
    {
        var log = new List<string>();
        StartGame();
        using var reader = new EventFileReader(_path, log.Add);
        reader.Poll();

        Write("nonsense\n1\t1\tfuture_event\t9\n\0\0\n1\t2\tdied\n");

        Assert.Equal([new DiedEvent(2)], reader.Poll());
        Assert.Single(log);
    }

    [Fact]
    public void LongBacklogAndOverlongLine_DoNotLoseLaterEvents()
    {
        StartGame();
        using var reader = new EventFileReader(_path);
        reader.Poll();

        var text = new StringBuilder();
        for (int i = 1; i <= 10_000; i++)
        {
            text.Append($"1\t{i}\talive\t0\t1\n");
        }

        text.Append('x', 200_000).Append("\n1\t10001\tdied\n");
        Write(text.ToString());

        IReadOnlyList<GameEvent> events = reader.Poll();
        Assert.Equal(10_001, events.Count);
        Assert.Equal(new DiedEvent(10_001), events[^1]);
    }

    // Opens the file as the C runtime behind Lua's io.open(path, "wb") does: emptied, and shared for reading and writing.
    private void StartGame()
    {
        _game?.Dispose();
        _game = new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, bufferSize: 0);
    }

    private void Write(string text)
    {
        _game!.Write(Encoding.UTF8.GetBytes(text));
        _game.Flush();
    }
}
