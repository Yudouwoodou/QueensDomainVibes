using System.Text.Json;
using System.Text.Json.Serialization;
using QueensDomainVibes.Core;
using QueensDomainVibes.Transport;

namespace QueensDomainVibes.Config;

/// <summary>Checked settings. Values missing from the JSON file have their defaults from the signal matrix.</summary>
public sealed record ModConfig
{
    private const double MaxMasterScale = 5;
    private const int MaxCooldownMs = 60_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    public static ModConfig Default { get; } = new();

    public int Port { get; init; } = 7398;

    /// <summary>Multiplies every strength.</summary>
    public double MasterScale { get; init; } = 1;

    /// <summary>World rumble up to this distance, in Unreal units, plays at full strength.</summary>
    public double WorldFullStrengthDistance { get; init; } = 300;

    /// <summary>World rumble from this distance on does not play.</summary>
    public double WorldSilentDistance { get; init; } = 1500;

    /// <summary>Show each effect in the console.</summary>
    public bool LogSignals { get; init; } = true;

    /// <summary>A profile for every signal in the matrix.</summary>
    public IReadOnlyDictionary<string, SignalProfile> Signals { get; init; } = SignalCatalog.Defaults;

    /// <exception cref="FormatException">The text is not valid JSON, or a setting is unknown or out of range.</exception>
    public static ModConfig Parse(string json)
    {
        ConfigFile file;
        try
        {
            file = JsonSerializer.Deserialize<ConfigFile>(json, JsonOptions)
                   ?? throw new FormatException("the file holds no settings");
        }
        catch (JsonException ex)
        {
            throw new FormatException(ex.Message, ex);
        }

        var signals = new Dictionary<string, SignalProfile>(SignalCatalog.Defaults);
        foreach ((string name, SignalSettings? settings) in file.Signals ?? [])
        {
            if (!signals.TryGetValue(name, out SignalProfile? profile) || settings == null)
            {
                throw new FormatException($"unknown or empty signal \"{name}\"");
            }

            signals[name] = Apply(settings, profile);
        }

        var config = new ModConfig
        {
            Port = file.Port ?? Default.Port,
            MasterScale = file.MasterScale ?? Default.MasterScale,
            WorldFullStrengthDistance = file.WorldFullStrengthDistance ?? Default.WorldFullStrengthDistance,
            WorldSilentDistance = file.WorldSilentDistance ?? Default.WorldSilentDistance,
            LogSignals = file.LogSignals ?? Default.LogSignals,
            Signals = signals
        };

        Require(config.Port is >= 1 and <= 65535, "port must be from 1 to 65535");
        Require(config.MasterScale is >= 0 and <= MaxMasterScale, $"masterScale must be from 0 to {MaxMasterScale}");
        Require(config.WorldFullStrengthDistance >= 0, "worldFullStrengthDistance must not be negative");
        Require(config.WorldSilentDistance > config.WorldFullStrengthDistance,
            "worldSilentDistance must be greater than worldFullStrengthDistance");
        return config;
    }

    public string ToJson() => JsonSerializer.Serialize(
        new ConfigFile
        {
            Port = Port,
            MasterScale = MasterScale,
            WorldFullStrengthDistance = WorldFullStrengthDistance,
            WorldSilentDistance = WorldSilentDistance,
            LogSignals = LogSignals,
            Signals = Signals.ToDictionary(pair => pair.Key, pair => (SignalSettings?)ToSettings(pair.Value))
        },
        JsonOptions);

    private static SignalProfile Apply(SignalSettings settings, SignalProfile profile)
    {
        string name = profile.Name;
        bool isStream = profile.Seconds == null;
        Require(!isStream || settings is { Seconds: null, Pattern: null, CooldownMs: null },
            $"{name}: only enabled and strength can be set, because it plays until the game ends it");

        SignalProfile result = profile with
        {
            Enabled = settings.Enabled ?? profile.Enabled,
            Strength = settings.Strength ?? profile.Strength,
            Seconds = settings.Seconds ?? profile.Seconds,
            Pattern = settings.Pattern ?? profile.Pattern,
            CooldownMs = settings.CooldownMs ?? profile.CooldownMs
        };

        Require(result.Strength is >= 0 and <= 100, $"{name}: strength must be from 0 to 100");
        Require(result.Seconds is null or (>= CowTipperProtocol.MinEffectSeconds and <= CowTipperProtocol.MaxEffectSeconds),
            $"{name}: seconds must be from {CowTipperProtocol.MinEffectSeconds} to {CowTipperProtocol.MaxEffectSeconds}");
        Require(CowTipperProtocol.Patterns.Contains(result.Pattern),
            $"{name}: pattern must be one of {string.Join(", ", CowTipperProtocol.Patterns)}");
        Require(result.CooldownMs is >= 0 and <= MaxCooldownMs, $"{name}: cooldownMs must be from 0 to {MaxCooldownMs}");
        return result;
    }

    private static SignalSettings ToSettings(SignalProfile profile)
    {
        bool isStream = profile.Seconds == null;
        return new SignalSettings
        {
            Enabled = profile.Enabled,
            Strength = profile.Strength,
            Seconds = profile.Seconds,
            Pattern = isStream ? null : profile.Pattern,
            CooldownMs = isStream ? null : profile.CooldownMs
        };
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new FormatException(message);
        }
    }

    // The JSON file. Everything is optional.
    private sealed record ConfigFile
    {
        public int? Port { get; init; }
        public double? MasterScale { get; init; }
        public double? WorldFullStrengthDistance { get; init; }
        public double? WorldSilentDistance { get; init; }
        public bool? LogSignals { get; init; }
        public Dictionary<string, SignalSettings?>? Signals { get; init; }
    }

    private sealed record SignalSettings
    {
        public bool? Enabled { get; init; }
        public int? Strength { get; init; }
        public double? Seconds { get; init; }
        public string? Pattern { get; init; }
        public int? CooldownMs { get; init; }
    }
}
