namespace QueensDomainVibes.Core;

/// <summary>How one row of the signal matrix vibrates.</summary>
/// <param name="Seconds">Length of the effect, or null for the row that only plays as a stream.</param>
public sealed record SignalProfile(
    string Name,
    bool Enabled,
    int Strength,
    double? Seconds,
    string Pattern,
    int CooldownMs);
