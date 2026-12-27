using System.Text.Json;

namespace QueensDomainVibes.Transport;

public sealed record CowTipperServerFrame(string Type, int? ApiVersion, int? ToyCount, string? ErrorMessage);

/// <summary>Builds and reads Mod API messages. Every outgoing value is limited to its allowed range here.</summary>
public static class CowTipperProtocol
{
    public const string ModName = "queens-domain-vibe";
    public const int MaxActionLength = 64;
    public const int MinTtlMs = 100;
    public const int MaxTtlMs = 5000;
    public const int DefaultTtlMs = 1500;
    public const double MinEffectSeconds = 0.1;
    public const double MaxEffectSeconds = 60.0;

    private const string DefaultPattern = "steady";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyList<string> Patterns { get; } = [DefaultPattern, "earthquake", "fireworks", "wave", "pulse"];

    public static int ClampLevel(int value) => Math.Clamp(value, 0, 100);

    public static string BuildHello(string version) =>
        Serialize(new { Type = "hello", Mod = ModName, Version = version });

    public static string BuildEffect(int strength, double seconds, string pattern, int intensity) =>
        Serialize(new
        {
            Type = "effect",
            Strength = Math.Clamp(strength, 1, 100),
            Seconds = ClampSeconds(seconds),
            Pattern = Patterns.Contains(pattern) ? pattern : DefaultPattern,
            Intensity = ClampLevel(intensity)
        });

    public static string BuildLevels(int allLevel, int intensity, string action, int ttlMs = DefaultTtlMs) =>
        Serialize(new
        {
            Type = "levels",
            All = ClampLevel(allLevel),
            Intensity = ClampLevel(intensity),
            Action = action.Length <= MaxActionLength ? action : action[..MaxActionLength],
            Ttl = Math.Clamp(ttlMs, MinTtlMs, MaxTtlMs)
        });

    public static string BuildStop() => Serialize(new { Type = "stop" });

    /// <summary>Returns null for anything that is not a JSON object with a text <c>type</c>.</summary>
    public static CowTipperServerFrame? ParseServerFrame(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || GetText(root, "type") is not { } type)
            {
                return null;
            }

            int? apiVersion = root.TryGetProperty("apiVersion", out JsonElement version) &&
                              version.ValueKind == JsonValueKind.Number &&
                              version.TryGetInt32(out int number)
                ? number
                : null;
            int? toyCount = root.TryGetProperty("toys", out JsonElement toys) && toys.ValueKind == JsonValueKind.Array
                ? toys.GetArrayLength()
                : null;
            return new CowTipperServerFrame(type, apiVersion, toyCount, GetText(root, "message"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static double ClampSeconds(double seconds) => double.IsFinite(seconds)
        ? Math.Round(Math.Clamp(seconds, MinEffectSeconds, MaxEffectSeconds), 3, MidpointRounding.AwayFromZero)
        : MinEffectSeconds;

    private static string? GetText(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string Serialize<T>(T message) => JsonSerializer.Serialize(message, SerializerOptions);
}
