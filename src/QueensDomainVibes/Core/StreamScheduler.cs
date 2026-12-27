using QueensDomainVibes.Transport;

namespace QueensDomainVibes.Core;

public interface IStreamScheduler
{
    /// <summary>Starts a loop that plays until <see cref="EndLoop"/>, or changes its level.</summary>
    void StartLoop(int id, int level);

    void EndLoop(int id);

    /// <summary>Keeps a loop without an id playing. It ends by itself when the requests stop.</summary>
    void RefreshUntrackedLoop(string name, int level);

    /// <summary>Ends every loop at once. Returns true if a stream was playing, so that <c>stop</c> was sent.</summary>
    bool ClearAllSustained();
}

/// <summary>
/// Turns active loops into one CowTipper stream at the highest level, and sends one <c>stop</c> when the last ends.
/// Not thread-safe: the main loop makes every call.
/// </summary>
public sealed class StreamScheduler : IStreamScheduler
{
    public static readonly TimeSpan UntrackedLoopTimeout = TimeSpan.FromSeconds(0.6);
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(0.5);

    private readonly ICowTipperTransport _transport;
    private readonly Func<TimeSpan> _clock;
    private readonly Dictionary<int, int> _loops = [];
    private readonly Dictionary<string, (int Level, TimeSpan LastRequest)> _untrackedLoops = [];

    private bool _streaming;
    private int _lastLevel;
    private TimeSpan _lastSent;

    public StreamScheduler(ICowTipperTransport transport, Func<TimeSpan> clock)
    {
        _transport = transport;
        _clock = clock;
    }

    public void StartLoop(int id, int level) => _loops[id] = level;

    public void EndLoop(int id) => _loops.Remove(id);

    public void RefreshUntrackedLoop(string name, int level) => _untrackedLoops[name] = (level, _clock());

    public bool ClearAllSustained()
    {
        _loops.Clear();
        _untrackedLoops.Clear();
        return StopStream();
    }

    /// <summary>Sends the stream when it starts, changes or needs a refresh, and stops it when no loop is left.</summary>
    public void Tick()
    {
        TimeSpan now = _clock();
        foreach ((string name, (_, TimeSpan lastRequest)) in _untrackedLoops)
        {
            if (now - lastRequest >= UntrackedLoopTimeout)
            {
                _untrackedLoops.Remove(name);
            }
        }

        int level = _loops.Values.Concat(_untrackedLoops.Values.Select(loop => loop.Level)).DefaultIfEmpty(0).Max();
        if (level <= 0)
        {
            StopStream();
        }
        else if (!_streaming || level != _lastLevel || now - _lastSent >= RefreshInterval)
        {
            _streaming = true;
            _lastLevel = level;
            _lastSent = now;
            _transport.EnqueueLevels(level, level, "looped rumble");
        }
    }

    private bool StopStream()
    {
        if (!_streaming)
        {
            return false;
        }

        _streaming = false;
        _transport.EnqueueStop();
        return true;
    }
}
