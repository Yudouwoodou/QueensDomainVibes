using QueensDomainVibes.Config;
using QueensDomainVibes.Core;
using QueensDomainVibes.Events;
using Xunit;
using static QueensDomainVibes.Tests.FakeTransport;

namespace QueensDomainVibes.Tests;

/// <summary>SignalRouter and StreamScheduler together, driven the way Program drives them.</summary>
public sealed class SignalTests
{
    private const string LoopEffect = "RumbleLoop_FF";

    // The defaults, with the signals that are off by default turned on so that every row can be tested.
    private static readonly ModConfig AllSignalsOn = ModConfig.Parse("""
        {
          "signals": {
            "swing": { "enabled": true },
            "heavySwing": { "enabled": true },
            "landing": { "enabled": true }
          }
        }
        """);

    private readonly FakeClock _clock = new();
    private readonly FakeTransport _transport = new();
    private readonly StreamScheduler _scheduler;
    private readonly SignalRouter _router;

    public SignalTests()
    {
        _scheduler = new StreamScheduler(_transport, () => _clock.Now);
        _router = new SignalRouter(_transport, _scheduler, AllSignalsOn, () => _clock.Now);
        Alive();
    }

    [Theory]
    [InlineData("MeleeAttack_FF")]
    [InlineData("MeleeAttack_Heavy_FF")]
    [InlineData("Landed_FF")]
    public void SwingsAndLandings_AreOffByDefault_AndDoNotAffectAHit(string effect)
    {
        _router.UpdateConfig(ModConfig.Default);

        Rumble(effect);
        Rumble("Melee_DealtDamage_Resisted");

        Assert.Equal([Effect(30, 0.20)], _transport.Sent);
    }

    // The signal matrix from the plan, written out separately from SignalCatalog.
    [Theory]
    [InlineData("MeleeAttack_FF", 15, 0.15, 150)]
    [InlineData("MeleeAttack_Heavy_FF", 25, 0.25, 200)]
    [InlineData("ThrowDagger_FF", 25, 0.15, 100)]
    [InlineData("SmallImpact_FF", 25, 0.15, 100)]
    [InlineData("Melee_HitEnv", 25, 0.15, 150)]
    [InlineData("Melee_DealtDamage_Immune", 20, 0.15, 100)]
    [InlineData("Melee_DealtDamage_Resisted", 30, 0.20, 100)]
    [InlineData("Melee_DealtDamage_Normal", 45, 0.25, 100)]
    [InlineData("Melee_DealtDamage_Weakness", 65, 0.35, 100)]
    [InlineData("UltraMove_FF", 80, 0.80, 500)]
    [InlineData("TookDamage_FF", 65, 0.50, 200)]
    [InlineData("TookBigDamage_FF", 90, 0.90, 300)]
    [InlineData("PoisonDamageTick_FF", 30, 0.25, 300)]
    [InlineData("MagicFireDamageTick_FF", 30, 0.25, 300)]
    [InlineData("MagicPoisonDamageTick", 30, 0.25, 300)]
    [InlineData("FellInPit_FF", 80, 0.80, 1000)]
    [InlineData("Died_FF", 100, 2.00, 3000)]
    [InlineData("GroundedFSMove_FF", 25, 0.20, 150)]
    [InlineData("InAirFlyingSwordMove_FF", 25, 0.20, 150)]
    [InlineData("Landed_FF", 15, 0.12, 200)]
    [InlineData("PotionDrink_FF", 25, 0.50, 500, "wave")]
    [InlineData("SmallBump_FF", 25, 0.20, 200)]
    [InlineData("Bump_FF", 25, 0.20, 200)]
    [InlineData("InsertKey_FF", 25, 0.20, 200)]
    [InlineData("LeverPull_FF", 25, 0.20, 200)]
    [InlineData("BigImpact_FF", 60, 0.45, 200)]
    [InlineData("TrailingRumble_FF", 60, 0.45, 200)]
    [InlineData("HugeImpact_FF", 85, 0.70, 300)]
    [InlineData("SomethingNew_FF", 25, 0.20, 200)]
    [InlineData("low_health_beat", 25, 0.20, 400)]
    public void EffectRow_HasItsStrengthLengthPatternAndCooldown(
        string effect, int strength, double seconds, int cooldownMs, string pattern = "steady")
    {
        void Play()
        {
            Alive();
            if (effect == "low_health_beat")
            {
                _router.Handle(new LowHealthBeatEvent(0));
            }
            else
            {
                Rumble(effect);
            }
        }

        Play();
        Assert.Equal([Effect(strength, seconds, pattern)], _transport.TakeSent());

        _clock.Advance(cooldownMs - 1);
        Play();
        Assert.Empty(_transport.TakeSent());

        _clock.Advance(1);
        Play();
        Assert.Equal([Effect(strength, seconds, pattern)], _transport.TakeSent());
    }

    [Theory]
    [InlineData("RumbleLoop_FF")]
    [InlineData("Platform_RumbleLoop_FF")]
    [InlineData("CrushingLance_RumbleLoop_FF")]
    public void LoopRow_StreamsAt25_AndUsesTheFallbackLengthWhenPlayedOnce(string effect)
    {
        Loop(1, effect);
        _scheduler.Tick();
        Assert.Equal([Levels(25)], _transport.TakeSent());

        Rumble(effect);
        Assert.Equal([Effect(25, 0.20)], _transport.TakeSent());
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(300, 60)]
    [InlineData(900, 30)]
    [InlineData(1499, 0)]
    [InlineData(1500, 0)]
    [InlineData(999999, 0)]
    public void WorldRumble_FadesWithDistance(double distance, int expected)
    {
        Rumble("BigImpact_FF", fromPlayer: false, distance: distance);

        Assert.Equal(expected == 0 ? [] : [Effect(expected, 0.45)], _transport.Sent);
    }

    [Fact]
    public void PlayerRumble_IgnoresDistance()
    {
        Rumble("BigImpact_FF", distance: 999999);

        Assert.Equal([Effect(60, 0.45)], _transport.Sent);
    }

    [Theory]
    [InlineData(0.0, 30)]
    [InlineData(0.8, 48)]
    [InlineData(1.5, 90)]
    [InlineData(9.0, 90)]
    public void GameIntensity_IsLimited(double intensity, int expected)
    {
        Rumble("BigImpact_FF", intensity: intensity);

        Assert.Equal([Effect(expected, 0.45)], _transport.Sent);
    }

    [Fact]
    public void Merge_SendsALaterEffectOnlyIfItIsStronger()
    {
        Rumble("Melee_DealtDamage_Normal"); // 45, sent
        _clock.Advance(40);
        Rumble("MeleeAttack_FF"); // 15, weaker
        Rumble("SomethingNew_FF", intensity: 1.5); // 38, weaker
        _clock.Advance(40);
        Rumble("BigImpact_FF"); // 60, stronger and still within 80 ms
        Rumble("UltraMove_FF", intensity: 0.75); // 60, only equal

        Assert.Equal([Effect(45, 0.25), Effect(60, 0.45)], _transport.TakeSent());

        // The moment is counted from its first effect, so it is over now.
        _clock.Advance(1);
        Rumble("MeleeAttack_FF");
        Assert.Equal([Effect(15, 0.15)], _transport.Sent);
    }

    [Fact]
    public void MergedEffect_DoesNotStartItsCooldown()
    {
        Rumble("BigImpact_FF");
        Rumble("Landed_FF"); // Merged away. Its cooldown is 200 ms.
        _clock.Advance(100);
        Rumble("Landed_FF");

        Assert.Equal([Effect(60, 0.45), Effect(15, 0.12)], _transport.Sent);
    }

    [Fact]
    public void EffectStoppedByItsCooldown_NeitherExtendsItNorCountsAsAMoment()
    {
        Rumble("TookBigDamage_FF"); // 300 ms cooldown
        _clock.Advance(250);
        Rumble("TookBigDamage_FF"); // Suppressed. As a moment of strength 90 it would hide the swing.
        Rumble("MeleeAttack_FF");
        _clock.Advance(50);
        Rumble("TookBigDamage_FF");

        Assert.Equal([Effect(90, 0.90), Effect(15, 0.15), Effect(90, 0.90)], _transport.Sent);
    }

    [Fact]
    public void SilentEffects_LeaveCooldownAndMomentAlone()
    {
        Rumble("BigImpact_FF", fromPlayer: false, distance: 5000);
        _router.Handle(new AliveEvent(0, Paused: true, PlayerPresent: true));
        Rumble("BigImpact_FF");
        Alive();
        _router.ToggleMute();
        Rumble("BigImpact_FF");
        _router.ToggleMute();
        _transport.Sent.Clear();

        Rumble("BigImpact_FF");

        Assert.Equal([Effect(60, 0.45)], _transport.Sent);
    }

    [Fact]
    public void OneShots_DoNotPlayWhilePausedMutedOrWithoutAliveEvents()
    {
        void PlayAll()
        {
            Rumble("BigImpact_FF");
            _router.Handle(new LowHealthBeatEvent(0));
        }

        _router.Handle(new AliveEvent(0, Paused: true, PlayerPresent: true));
        PlayAll();
        Assert.Empty(_transport.Sent);

        Alive();
        _clock.Advance(1500);
        PlayAll();
        Assert.Empty(_transport.Sent);

        Alive();
        _router.Handle(new SessionEvent(0, "0.1.0"));
        PlayAll();
        Assert.Empty(_transport.Sent);

        Alive();
        _router.ToggleMute();
        _transport.Sent.Clear();
        PlayAll();
        Assert.Empty(_transport.Sent);

        _router.ToggleMute();
        PlayAll();
        Assert.Equal([Effect(60, 0.45)], _transport.Sent);
    }

    [Fact]
    public void BeforeTheFirstAliveEvent_NothingPlays()
    {
        var transport = new FakeTransport();
        var scheduler = new StreamScheduler(transport, () => _clock.Now);
        var router = new SignalRouter(transport, scheduler, ModConfig.Default, () => _clock.Now);

        router.Handle(new RumbleEvent(1, "BigImpact_FF", 1, false, true, 0, 0));
        router.Handle(new RumbleEvent(2, LoopEffect, 1, true, true, 0, 1));
        router.Tick();
        scheduler.Tick();

        Assert.Equal(GameState.NotResponding, router.GameState);
        Assert.Empty(transport.Sent);
    }

    [Fact]
    public void TrackedLoop_PlaysUntilLoopEnd_WithRefreshes_AndOneStop()
    {
        Loop(3);
        RunFor(3000);
        List<string> sent = _transport.TakeSent();
        Assert.All(sent, message => Assert.Equal(Levels(25), message));
        Assert.InRange(sent.Count, 6, 7); // Every 0.5 s, so well within the required second.

        _router.Handle(new LoopEndEvent(0, 99)); // Some other loop
        RunFor(100);
        Assert.DoesNotContain(Stop, _transport.TakeSent());

        _router.Handle(new LoopEndEvent(0, 3));
        RunFor(3000);
        Assert.Equal([Stop], _transport.Sent);
    }

    [Fact]
    public void UntrackedLoop_EndsAfterTheRequestsStop_WithOneStop()
    {
        for (int i = 0; i < 10; i++)
        {
            Loop(0);
            RunFor(200);
        }

        // The last request is 200 ms old here.
        Assert.DoesNotContain(Stop, _transport.TakeSent());
        RunFor(390);
        Assert.DoesNotContain(Stop, _transport.TakeSent());
        RunFor(10);
        Assert.Equal([Stop], _transport.TakeSent());
        RunFor(3000);
        Assert.Empty(_transport.Sent);
    }

    [Fact]
    public void SeveralLoops_PlayTheHighestLevel_AndStopOnceAfterTheLast()
    {
        Loop(1);
        Loop(2, intensity: 1.5);
        _scheduler.Tick();
        _router.Handle(new LoopEndEvent(0, 2));
        _scheduler.Tick();
        _router.Handle(new LoopEndEvent(0, 1));
        _scheduler.Tick();
        _scheduler.Tick();

        Assert.Equal([Levels(38), Levels(25), Stop], _transport.Sent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void LoopAtUnknownDistance_DoesNotPlay(int loopId)
    {
        _router.Handle(new RumbleEvent(0, LoopEffect, 1, true, false, 999999, loopId));
        RunFor(1000);

        Assert.Empty(_transport.Sent);
    }

    public static TheoryData<GameEvent> EventsThatEndStreams =>
    [
        new DiedEvent(0),
        new RespawnedEvent(0),
        new SessionEvent(0, "0.1.0"),
        new AliveEvent(0, Paused: true, PlayerPresent: true),
        new AliveEvent(0, Paused: false, PlayerPresent: false)
    ];

    [Theory]
    [MemberData(nameof(EventsThatEndStreams))]
    public void StreamSafety_EventEndsBothKindsOfLoop_WithOneStop(GameEvent gameEvent)
    {
        Loop(1);
        Loop(0);
        _scheduler.Tick();
        _transport.Sent.Clear();

        _router.Handle(gameEvent);
        Assert.Equal([Stop], _transport.TakeSent()); // At once, not on the next tick.

        _router.Handle(gameEvent);
        RunFor(3000);
        Assert.Empty(_transport.Sent);
    }

    [Fact]
    public void StreamSafety_SilenceFromTheGameEndsStreams_WithOneStop()
    {
        Loop(1);
        _scheduler.Tick();
        for (int elapsed = 0; elapsed < 1490; elapsed += 10)
        {
            _clock.Advance(10);
            Tick();
        }

        Assert.DoesNotContain(Stop, _transport.TakeSent());
        _clock.Advance(10);
        Tick();
        Assert.Equal([Stop], _transport.TakeSent());

        // The game coming back does not bring the loop back.
        RunFor(3000);
        Assert.Empty(_transport.Sent);
    }

    [Fact]
    public void StreamSafety_ChangedSettingsEndStreams_WithOneStop()
    {
        Loop(1);
        _scheduler.Tick();
        _transport.Sent.Clear();

        _router.UpdateConfig(ModConfig.Default);
        RunFor(1000);

        Assert.Equal([Stop], _transport.Sent);
    }

    [Theory]
    [MemberData(nameof(EventsThatEndStreams))]
    public void WithoutAStream_NoStopIsSent(GameEvent gameEvent)
    {
        Rumble("BigImpact_FF");
        _router.Handle(gameEvent);
        RunFor(1000);
        _clock.Advance(5000);
        Tick();

        Assert.Equal([Effect(60, 0.45)], _transport.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mute_SendsOneStopAtOnce_AndNothingAfterIt(bool withLoop)
    {
        if (withLoop)
        {
            Loop(1);
            _scheduler.Tick();
        }

        Rumble("Died_FF");
        _transport.Sent.Clear();

        _router.ToggleMute();
        Assert.True(_router.Muted);
        Assert.Equal([Stop], _transport.TakeSent());

        Loop(2);
        Loop(0);
        Rumble("BigImpact_FF");
        RunFor(3000);
        Assert.Empty(_transport.Sent);

        _router.ToggleMute();
        RunFor(1000);
        Assert.Empty(_transport.Sent);
        Loop(4);
        Tick();
        Assert.Equal([Levels(25)], _transport.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Death_StopsStreamsBeforeItsEffect_AndNothingCutsTheEffectShort(bool effectBeforeDiedEvent)
    {
        Loop(1);
        Loop(0);
        _scheduler.Tick();
        _transport.Sent.Clear();

        if (effectBeforeDiedEvent)
        {
            Rumble("Died_FF");
            Loop(0); // An elevator on keyboard and mouse keeps asking.
            _scheduler.Tick();
            _router.Handle(new DiedEvent(0));
        }
        else
        {
            _router.Handle(new DiedEvent(0));
            Loop(0);
            _scheduler.Tick();
            _transport.Sent.RemoveAt(_transport.Sent.Count - 1); // That short-lived stream
            Rumble("Died_FF");
            _transport.Sent.RemoveAt(_transport.Sent.Count - 2); // and its stop.
        }

        // While the effect plays: more loop requests, the player gone, a respawn and a silent game.
        Loop(0);
        Loop(2);
        _router.Handle(new AliveEvent(0, Paused: false, PlayerPresent: false));
        _router.Handle(new LoopEndEvent(0, 2));
        _router.Handle(new RespawnedEvent(0));
        for (int i = 0; i < 199; i++)
        {
            _clock.Advance(10);
            Tick();
        }

        Assert.Equal([Stop, Effect(100, 2)], _transport.TakeSent());

        // Loops play again once the effect is over.
        _clock.Advance(10);
        Alive();
        Loop(5);
        Tick();
        Assert.Equal([Levels(25)], _transport.Sent);
    }

    [Fact]
    public void Config_ScalesTurnsOffAndChangesSignals()
    {
        _router.UpdateConfig(ModConfig.Parse("""
            {
              "masterScale": 0.5,
              "signals": {
                "swing": { "enabled": false },
                "loop": { "enabled": false },
                "bigImpact": { "strength": 80, "seconds": 1, "pattern": "pulse", "cooldownMs": 0 }
              }
            }
            """));

        Rumble("MeleeAttack_FF");
        Loop(1);
        Rumble(LoopEffect);
        Rumble("BigImpact_FF");
        RunFor(1000);

        Assert.Equal([Effect(40, 1, "pulse")], _transport.Sent);
    }

    [Fact]
    public void MasterScaleOfZero_IsSilent()
    {
        _router.UpdateConfig(ModConfig.Parse("""{ "masterScale": 0 }"""));

        Rumble("Died_FF");
        Loop(1);
        RunFor(1000);

        Assert.Empty(_transport.Sent);
    }

    [Fact]
    public void GameState_FollowsAliveEvents()
    {
        Assert.Equal(GameState.Playing, _router.GameState);
        _router.Handle(new AliveEvent(0, false, false));
        Assert.Equal(GameState.NoPlayer, _router.GameState);
        _router.Handle(new AliveEvent(0, true, true));
        Assert.Equal(GameState.Paused, _router.GameState);
        _clock.Advance(1500);
        Assert.Equal(GameState.NotResponding, _router.GameState);
    }

    private void Alive() => _router.Handle(new AliveEvent(0, Paused: false, PlayerPresent: true));

    private void Rumble(string effect, double intensity = 1, bool fromPlayer = true, double distance = 0) =>
        _router.Handle(new RumbleEvent(0, effect, intensity, false, fromPlayer, distance, 0));

    private void Loop(int id, string effect = LoopEffect, double intensity = 1) =>
        _router.Handle(new RumbleEvent(0, effect, intensity, true, true, 0, id));

    private void Tick()
    {
        _router.Tick();
        _scheduler.Tick();
    }

    /// <summary>Lets time pass in 10 ms steps, with the game alive and playing.</summary>
    private void RunFor(int milliseconds)
    {
        for (int elapsed = 0; elapsed < milliseconds; elapsed += 10)
        {
            _clock.Advance(10);
            Alive();
            Tick();
        }
    }
}
