using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace QueensDomainVibes.Events;

public static class EventLineParser
{
    private const string FormatVersion = "1";
    private const int HeaderFields = 3;

    /// <summary>Returns false for unknown event types, other format versions and malformed lines.</summary>
    public static bool TryParse(string line, [NotNullWhen(true)] out GameEvent? gameEvent)
    {
        gameEvent = null;

        string[] fields = line.TrimEnd('\r').Split('\t');
        if (fields.Length < HeaderFields ||
            fields[0] != FormatVersion ||
            !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out long sequence))
        {
            return false;
        }

        ReadOnlySpan<string> values = fields.AsSpan(HeaderFields);
        gameEvent = fields[2] switch
        {
            "session" when values.Length == 1 => new SessionEvent(sequence, values[0]),
            "alive" => ParseAlive(sequence, values),
            "rumble" => ParseRumble(sequence, values),
            "loop_end" when values.Length == 1 && TryParseId(values[0], out int id) => new LoopEndEvent(sequence, id),
            "low_health_beat" when values.Length == 0 => new LowHealthBeatEvent(sequence),
            "died" when values.Length == 0 => new DiedEvent(sequence),
            "respawned" when values.Length == 0 => new RespawnedEvent(sequence),
            _ => null
        };
        return gameEvent != null;
    }

    private static AliveEvent? ParseAlive(long sequence, ReadOnlySpan<string> values) =>
        values.Length == 2 && TryParseFlag(values[0], out bool paused) && TryParseFlag(values[1], out bool present)
            ? new AliveEvent(sequence, paused, present)
            : null;

    private static RumbleEvent? ParseRumble(long sequence, ReadOnlySpan<string> values)
    {
        if (values.Length != 6 ||
            values[0].Length == 0 ||
            !TryParseNumber(values[1], out double intensity) ||
            !TryParseFlag(values[2], out bool looping) ||
            values[3] is not ("player" or "world") ||
            !TryParseNumber(values[4], out double distance) ||
            distance < 0 ||
            !TryParseId(values[5], out int loopId))
        {
            return null;
        }

        return new RumbleEvent(sequence, values[0], intensity, looping, values[3] == "player", distance, loopId);
    }

    private static bool TryParseFlag(string text, out bool value)
    {
        value = text == "1";
        return text is "0" or "1";
    }

    private static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) &&
        double.IsFinite(value);

    private static bool TryParseId(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
