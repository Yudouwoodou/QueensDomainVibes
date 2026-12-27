namespace QueensDomainVibes.Core;

/// <summary>The signal matrix: which game effect belongs to which signal, and each signal's default profile.</summary>
public sealed class SignalCatalog
{
    public const string Died = "died";
    public const string LowHealthBeat = "lowHealthBeat";
    public const string Loop = "loop";
    public const string Fallback = "fallback";

    private static readonly (SignalProfile Profile, string[] EffectNames)[] Matrix =
    [
        // Swings and landings happen too often to be on by default. They keep their rows: without one, an effect
        // would play as the fallback.
        Off("swing", 15, 0.15, 150, "MeleeAttack_FF"),
        Off("heavySwing", 25, 0.25, 200, "MeleeAttack_Heavy_FF"),
        Row("throwOrShoot", 25, 0.15, 100, "ThrowDagger_FF", "SmallImpact_FF"),
        Row("hitScenery", 25, 0.15, 150, "Melee_HitEnv"),
        Row("hitImmune", 20, 0.15, 100, "Melee_DealtDamage_Immune"),
        Row("hitResisted", 30, 0.20, 100, "Melee_DealtDamage_Resisted"),
        Row("hitNormal", 45, 0.25, 100, "Melee_DealtDamage_Normal"),
        Row("hitWeakness", 65, 0.35, 100, "Melee_DealtDamage_Weakness"),
        Row("ultraMove", 80, 0.80, 500, "UltraMove_FF"),
        Row("tookDamage", 65, 0.50, 200, "TookDamage_FF"),
        Row("tookBigDamage", 90, 0.90, 300, "TookBigDamage_FF"),
        Row("damageTick", 30, 0.25, 300, "PoisonDamageTick_FF", "MagicFireDamageTick_FF", "MagicPoisonDamageTick"),
        Row("fellInPit", 80, 0.80, 1000, "FellInPit_FF"),
        Row(Died, 100, 2.00, 3000, "Died_FF"),
        Row(LowHealthBeat, 25, 0.20, 400),
        Row("dash", 25, 0.20, 150, "GroundedFSMove_FF", "InAirFlyingSwordMove_FF"),
        Off("landing", 15, 0.12, 200, "Landed_FF"),
        (new SignalProfile("drinkPotion", true, 25, 0.50, "wave", 500), ["PotionDrink_FF"]),
        Row("smallBump", 25, 0.20, 200, "SmallBump_FF", "Bump_FF", "InsertKey_FF", "LeverPull_FF"),
        Row("bigImpact", 60, 0.45, 200, "BigImpact_FF", "TrailingRumble_FF"),
        Row("hugeImpact", 85, 0.70, 300, "HugeImpact_FF"),
        (new SignalProfile(Loop, true, 25, null, "steady", 0),
            ["RumbleLoop_FF", "Platform_RumbleLoop_FF", "CrushingLance_RumbleLoop_FF"]),
        Row(Fallback, 25, 0.20, 200)
    ];

    // Unreal names ignore case.
    private static readonly Dictionary<string, string> SignalByEffect = Matrix
        .SelectMany(row => row.EffectNames.Select(effect => (effect, row.Profile.Name)))
        .ToDictionary(pair => pair.effect, pair => pair.Name, StringComparer.OrdinalIgnoreCase);

    private readonly IReadOnlyDictionary<string, SignalProfile> _profiles;

    /// <param name="profiles">A profile for every name in <see cref="Defaults"/>.</param>
    public SignalCatalog(IReadOnlyDictionary<string, SignalProfile> profiles) => _profiles = profiles;

    /// <summary>The default profiles by signal name, in the order of the signal matrix.</summary>
    public static IReadOnlyDictionary<string, SignalProfile> Defaults { get; } =
        Matrix.ToDictionary(row => row.Profile.Name, row => row.Profile);

    /// <summary>The profile for a game effect, or the fallback profile when the effect is not in the matrix.</summary>
    public SignalProfile Resolve(string effectName) =>
        _profiles[SignalByEffect.GetValueOrDefault(effectName, Fallback)];

    public SignalProfile Get(string signalName) => _profiles[signalName];

    private static (SignalProfile, string[]) Row(
        string name, int strength, double seconds, int cooldownMs, params string[] effectNames) =>
        (new SignalProfile(name, true, strength, seconds, "steady", cooldownMs), effectNames);

    private static (SignalProfile, string[]) Off(
        string name, int strength, double seconds, int cooldownMs, params string[] effectNames) =>
        (new SignalProfile(name, false, strength, seconds, "steady", cooldownMs), effectNames);
}
