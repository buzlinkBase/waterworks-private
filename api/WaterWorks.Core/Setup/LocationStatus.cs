using WaterWorks.Domain.Setup;

namespace WaterWorks.Core.Setup;

/// <summary>What the web app needs to know about a location: set up yet, how far, or why it stopped.</summary>
public sealed record LocationStatus(
    string State,
    string? Step,
    string? Error,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    int SeedVersion,
    IReadOnlyList<string> Steps)
{
    /// <summary>The location has not finished the setup for the current release (or never started it).</summary>
    public bool NeedsSetup => State != nameof(LocationSetupState.Completed) || SeedVersion < SeedDefaults.Version;

    public static LocationStatus NotStarted { get; } = new(
        nameof(LocationSetupState.NotStarted), null, null, null, null, 0, LocationSetupSteps.All);
}
