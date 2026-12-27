using System.Text;
using Microsoft.Win32.SafeHandles;

namespace QueensDomainVibes.Events;

/// <summary>
/// Follows the event file. A file that already exists when the reader starts is joined at its end, so old events
/// never replay. A file that appears or is emptied later is read from its start.
/// </summary>
public sealed class EventFileReader : IDisposable
{
    private const int ChunkBytes = 64 * 1024;
    private const int TailBytes = 64;

    private readonly string _path;
    private readonly Action<string>? _log;
    private readonly byte[] _chunk = new byte[ChunkBytes];

    private SafeFileHandle? _file;
    private bool _joinAtEnd = true;
    private long _position;

    // The bytes just before _position. If they change, the game has emptied the file and already
    // written past the old position, which the file length alone would not show.
    private byte[] _tail = [];

    private bool _skipToNextLine;
    private long _lastSequence;
    private bool _reportedBadLine;

    public EventFileReader(string path, Action<string>? log = null)
    {
        _path = path;
        _log = log;
    }

    /// <summary>Returns the events written since the last call. Never waits, and never throws for file problems.</summary>
    public IReadOnlyList<GameEvent> Poll()
    {
        var events = new List<GameEvent>();
        try
        {
            if (TryOpen(out SafeFileHandle? file))
            {
                ReadNewLines(file, events);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Opened again on the next call, continuing from the same position.
            Close();
        }

        return events;
    }

    public void Dispose() => Close();

    private bool TryOpen([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SafeFileHandle? file)
    {
        if (_file == null)
        {
            try
            {
                // Sharing write access lets the game write to the file and empty it while it is open here.
                _file = File.OpenHandle(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                _joinAtEnd = false;
                MoveToStart();
            }
        }

        file = _file;
        if (file != null && _joinAtEnd)
        {
            MoveToEnd(file);
            _joinAtEnd = false;
        }

        return file != null;
    }

    private void ReadNewLines(SafeFileHandle file, List<GameEvent> events)
    {
        long length = RandomAccess.GetLength(file);
        if (length < _position || (length > _position && !TailIsUnchanged(file)))
        {
            MoveToStart();
        }

        while (_position < length)
        {
            int read = RandomAccess.Read(file, _chunk, _position);
            ReadOnlySpan<byte> data = _chunk.AsSpan(0, read);
            int complete = data.LastIndexOf((byte)'\n') + 1;

            if (complete == 0)
            {
                if (read < ChunkBytes)
                {
                    return; // A half-written line. It is read again once the rest has arrived.
                }

                // No real line is this long, so drop it instead of waiting for its end.
                complete = read;
                _skipToNextLine = true;
            }
            else
            {
                ParseLines(data[..complete], events);
            }

            _position += complete;
            byte[] seen = [.. _tail, .. data[..complete]];
            _tail = seen[^Math.Min(TailBytes, seen.Length)..];
        }
    }

    private void ParseLines(ReadOnlySpan<byte> data, List<GameEvent> events)
    {
        while (data.Length > 0)
        {
            int end = data.IndexOf((byte)'\n');
            string line = Encoding.UTF8.GetString(data[..end]);
            data = data[(end + 1)..];

            if (_skipToNextLine)
            {
                _skipToNextLine = false;
            }
            else if (EventLineParser.TryParse(line, out GameEvent? gameEvent))
            {
                AddEvent(gameEvent, events);
            }
            else if (!_reportedBadLine)
            {
                _reportedBadLine = true;
                _log?.Invoke($"Skipped an event line that could not be read (reported once per game start): {line}");
            }
        }
    }

    private void AddEvent(GameEvent gameEvent, List<GameEvent> events)
    {
        // The numbers only go down when the game has restarted. If its session line was missed, stand in for it.
        if (gameEvent.Sequence <= _lastSequence && gameEvent is not SessionEvent)
        {
            events.Add(new SessionEvent(gameEvent.Sequence, "unknown"));
        }

        _lastSequence = gameEvent.Sequence;
        events.Add(gameEvent);
    }

    private bool TailIsUnchanged(SafeFileHandle file)
    {
        Span<byte> current = stackalloc byte[TailBytes];
        current = current[.._tail.Length];
        int read = RandomAccess.Read(file, current, _position - _tail.Length);
        return current[..read].SequenceEqual(_tail);
    }

    private void MoveToStart()
    {
        _position = 0;
        _tail = [];
        _skipToNextLine = false;
        _lastSequence = 0;
        _reportedBadLine = false;
    }

    private void MoveToEnd(SafeFileHandle file)
    {
        long length = RandomAccess.GetLength(file);
        byte[] tail = new byte[Math.Min(TailBytes, length)];
        int read = RandomAccess.Read(file, tail, length - tail.Length);

        _tail = tail[..read];
        _position = length - tail.Length + read;
        _skipToNextLine = read > 0 && _tail[^1] != (byte)'\n';
    }

    private void Close()
    {
        _file?.Dispose();
        _file = null;
    }
}
