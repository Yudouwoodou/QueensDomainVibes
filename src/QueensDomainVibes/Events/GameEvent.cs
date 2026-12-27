namespace QueensDomainVibes.Events;

/// <summary>One line of the event file. The Lua mod writes them; see "Event file contract" in README.md.</summary>
public abstract record GameEvent(long Sequence);

/// <summary>The Lua mod loaded, so the game has just started.</summary>
public sealed record SessionEvent(long Sequence, string ModVersion) : GameEvent(Sequence);

/// <summary>Sent every 250 ms while the game runs.</summary>
public sealed record AliveEvent(long Sequence, bool Paused, bool PlayerPresent) : GameEvent(Sequence);

/// <summary>The game asked for a rumble effect. A <paramref name="LoopId"/> of 0 means the loop cannot be tracked.</summary>
public sealed record RumbleEvent(
    long Sequence,
    string EffectName,
    double Intensity,
    bool Looping,
    bool FromPlayer,
    double Distance,
    int LoopId) : GameEvent(Sequence);

public sealed record LoopEndEvent(long Sequence, int LoopId) : GameEvent(Sequence);

public sealed record LowHealthBeatEvent(long Sequence) : GameEvent(Sequence);

public sealed record DiedEvent(long Sequence) : GameEvent(Sequence);

public sealed record RespawnedEvent(long Sequence) : GameEvent(Sequence);
