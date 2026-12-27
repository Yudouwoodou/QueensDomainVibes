using QueensDomainVibes.Transport;

namespace QueensDomainVibes.Tests;

internal sealed class FakeClock
{
    public TimeSpan Now { get; private set; } = TimeSpan.FromHours(1);

    public void Advance(double milliseconds) => Now += TimeSpan.FromMilliseconds(milliseconds);
}

/// <summary>Records messages in the order they were sent.</summary>
internal sealed class FakeTransport : ICowTipperTransport
{
    public const string Stop = "stop";

    public List<string> Sent { get; } = [];

    public bool IsConnected => true;

    public static string Effect(int strength, double seconds, string pattern = "steady") =>
        FormattableString.Invariant($"effect {strength} {seconds} {pattern} intensity {strength}");

    public static string Levels(int level) => $"levels {level} intensity {level}";

    public void EnqueueEffect(int strength, double seconds, string pattern, int intensity) =>
        Sent.Add(FormattableString.Invariant($"effect {strength} {seconds} {pattern} intensity {intensity}"));

    public void EnqueueLevels(int allLevel, int intensity, string action, int ttlMs) =>
        Sent.Add($"levels {allLevel} intensity {intensity}");

    public void EnqueueStop() => Sent.Add(Stop);

    public List<string> TakeSent()
    {
        List<string> sent = [.. Sent];
        Sent.Clear();
        return sent;
    }
}
