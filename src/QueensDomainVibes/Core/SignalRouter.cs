using QueensDomainVibes.Config;
using QueensDomainVibes.Events;
using QueensDomainVibes.Transport;

namespace QueensDomainVibes.Core;

public enum GameState
{
    /// <summary>No recent sign of life: the game is closed, loading or frozen.</summary>
    NotResponding,
    NoPlayer,
    Paused,
    Playing
}

/// <summary>
/// Decides what each game event does: cooldowns, distance scaling, merging, mute and stream safety.
/// Not thread-safe: the main loop makes every call.
/// </summary>
public sealed class SignalRouter
{
    public static readonly TimeSpan AliveTimeout = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan MergeWindow = TimeSpan.FromMilliseconds(80);

    private const double MinGameIntensity = 0.5;
    private const double MaxGameIntensity = 1.5;

    private readonly ICowTipperTransport _transport;
    private readonly IStreamScheduler _scheduler;
    private readonly Func<TimeSpan> _clock;
    private readonly Action<string>? _log;

    private ModConfig _config;
    private SignalCatalog _catalog;

    private AliveEvent? _lastAlive;
    private TimeSpan _lastAliveTime;

    private readonly Dictionary<string, TimeSpan> _lastSentBySignal = [];
    private TimeSpan? _momentStart;
    private int _momentStrength;
    private TimeSpan? _deathEffectEnd;

    public SignalRouter(
        ICowTipperTransport transport,
        IStreamScheduler scheduler,
        ModConfig config,
        Func<TimeSpan> clock,
        Action<string>? log = null)
    {
        _transport = transport;
        _scheduler = scheduler;
        _clock = clock;
        _log = log;
        _config = config;
        _catalog = new SignalCatalog(config.Signals);
    }

    public bool Muted { get; private set; }

    public GameState GameState => _lastAlive switch
    {
        null => GameState.NotResponding,
        _ when _clock() - _lastAliveTime >= AliveTimeout => GameState.NotResponding,
        { Paused: true } => GameState.Paused,
        { PlayerPresent: false } => GameState.NoPlayer,
        _ => GameState.Playing
    };

    /// <summary>Uses new settings. Running loops end, because their levels came from the old settings.</summary>
    public void UpdateConfig(ModConfig config)
    {
        _config = config;
        _catalog = new SignalCatalog(config.Signals);
        _scheduler.ClearAllSustained();
    }

    public void ToggleMute()
    {
        Muted = !Muted;
        // Mute also cuts effects that are still playing, so it sends stop even when no stream is active.
        if (Muted && !_scheduler.ClearAllSustained())
        {
            _transport.EnqueueStop();
        }
    }

    public void Handle(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case SessionEvent:
                _scheduler.ClearAllSustained();
                _lastAlive = null;
                _lastSentBySignal.Clear();
                _momentStart = null;
                _deathEffectEnd = null;
                break;

            case AliveEvent alive:
                _lastAlive = alive;
                _lastAliveTime = _clock();
                if (alive.Paused || !alive.PlayerPresent)
                {
                    _scheduler.ClearAllSustained();
                }

                break;

            case RumbleEvent { Looping: true } rumble:
                HandleLoop(rumble);
                break;

            case RumbleEvent rumble:
                HandleOneShot(rumble);
                break;

            case LoopEndEvent loopEnd:
                _scheduler.EndLoop(loopEnd.LoopId);
                break;

            case LowHealthBeatEvent:
                SignalProfile beat = _catalog.Get(SignalCatalog.LowHealthBeat);
                SendEffect(beat, beat, Scale(beat.Strength, 1, 1), "low_health_beat");
                break;

            case DiedEvent or RespawnedEvent:
                _scheduler.ClearAllSustained();
                break;
        }
    }

    /// <summary>Ends the loops when the game has gone quiet. Call this after handling new events.</summary>
    public void Tick()
    {
        if (GameState == GameState.NotResponding)
        {
            _scheduler.ClearAllSustained();
        }
    }

    private void HandleOneShot(RumbleEvent rumble)
    {
        SignalProfile signal = _catalog.Resolve(rumble.EffectName);
        // A looped effect that the game plays only once has no length of its own.
        SignalProfile shape = signal.Seconds == null ? _catalog.Get(SignalCatalog.Fallback) : signal;
        int strength = Scale(signal.Strength, rumble.Intensity, DistanceFactor(rumble));
        SendEffect(signal, shape, strength, rumble.EffectName);
    }

    private void HandleLoop(RumbleEvent rumble)
    {
        SignalProfile signal = _catalog.Resolve(rumble.EffectName);
        bool deathEffectPlaying = _clock() < _deathEffectEnd;
        if (!signal.Enabled || Muted || GameState != GameState.Playing || deathEffectPlaying)
        {
            return;
        }

        int level = Scale(signal.Strength, rumble.Intensity, DistanceFactor(rumble));
        if (rumble.LoopId != 0)
        {
            _scheduler.StartLoop(rumble.LoopId, level);
        }
        else if (level > 0)
        {
            _scheduler.RefreshUntrackedLoop(rumble.EffectName, level);
        }
    }

    private void SendEffect(SignalProfile signal, SignalProfile shape, int strength, string source)
    {
        if (!signal.Enabled || strength <= 0 || Muted || GameState is GameState.NotResponding or GameState.Paused)
        {
            return;
        }

        // Only effects that are really sent start a cooldown or count towards the current moment.
        TimeSpan now = _clock();
        if (_lastSentBySignal.TryGetValue(signal.Name, out TimeSpan lastSent) &&
            now - lastSent < TimeSpan.FromMilliseconds(shape.CooldownMs))
        {
            return;
        }

        bool sameMoment = now - _momentStart <= MergeWindow;
        if (sameMoment && strength <= _momentStrength)
        {
            return;
        }

        double seconds = shape.Seconds ?? 0;
        if (signal.Name == SignalCatalog.Died)
        {
            // CowTipper's stop also cancels effects. Died_FF normally arrives before the died event, so end the
            // streams now, and start none until the effect is over. Then no later stop can cut it short.
            _scheduler.ClearAllSustained();
            _deathEffectEnd = now + TimeSpan.FromSeconds(seconds);
        }

        _lastSentBySignal[signal.Name] = now;
        _momentStart = sameMoment ? _momentStart : now;
        _momentStrength = strength;
        _transport.EnqueueEffect(strength, seconds, shape.Pattern, strength);

        if (_config.LogSignals)
        {
            _log?.Invoke($"{signal.Name}: {strength}% for {seconds:0.##} s ({source})");
        }
    }

    private int Scale(int strength, double gameIntensity, double distanceFactor)
    {
        double scaled = strength * _config.MasterScale *
                        Math.Clamp(gameIntensity, MinGameIntensity, MaxGameIntensity) * distanceFactor;
        return CowTipperProtocol.ClampLevel((int)Math.Round(scaled, MidpointRounding.AwayFromZero));
    }

    private double DistanceFactor(RumbleEvent rumble) => rumble.FromPlayer
        ? 1
        : Math.Clamp(
            (_config.WorldSilentDistance - rumble.Distance) /
            (_config.WorldSilentDistance - _config.WorldFullStrengthDistance), 0, 1);
}
