using System.Collections.Concurrent;

namespace QueensDomainVibes.Platform;

/// <summary>
/// Writes to the console on its own thread. Selecting text in a console window blocks writes to it, and that
/// must not hold up vibration or mute.
/// </summary>
public sealed class ConsoleLog : IDisposable
{
    private readonly BlockingCollection<string> _lines = new(boundedCapacity: 1000);
    private readonly Thread _writer;

    public ConsoleLog()
    {
        _writer = new Thread(WriteLines) { IsBackground = true, Name = "Console" };
        _writer.Start();
    }

    /// <summary>Never waits. Lines are dropped while the console is blocked and the queue is full.</summary>
    public void Write(string message) => _lines.TryAdd($"{DateTime.Now:HH:mm:ss} {message}");

    public void Dispose()
    {
        _lines.CompleteAdding();
        _writer.Join(TimeSpan.FromMilliseconds(500));
    }

    private void WriteLines()
    {
        foreach (string line in _lines.GetConsumingEnumerable())
        {
            Console.WriteLine(line);
        }
    }
}
